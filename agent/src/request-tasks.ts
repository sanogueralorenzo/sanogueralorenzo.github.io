import type { Context } from "@earendil-works/chord";
import { BACKGROUND_CONTEXT } from "@earendil-works/chord/context";
import { configure, defineTask, defineTool, UserEntry, type ConversationId, type EntryId, type Harness, type SubmissionId, type TaskId, type TaskRuntime, type Tx } from "@earendil-works/pi-durable";
import { Type } from "typebox";
import type { Agent } from "./agent.ts";
import { HomeDoc, agentText, type HomeData, type HomeMessage } from "./state.ts";

type DispatchDecision = { action: "start"; dependsOn: string[] } | { action: "revise" | "cancel"; targetId: string };
type WorkState = { phase: "ready" } | { phase: "fork"; entryId: number; cwd: string } | { phase: "execute"; conversationId: number; cwd: string };
type Input = { sourceId: string; sessionId: string };
type Runtime = TaskRuntime<Input, WorkState, null, object>;
const done = () => ({ status: "terminal" as const, outcome: { status: "completed" as const, result: null } });
export function requestsInSession(home: Readonly<HomeData>, sessionId: string) {
  const entries = new Set(home.entries.filter(entry => entry.sessionId === sessionId).map(entry => entry.id));
  return home.messages.filter(message => message.entryId !== null && entries.has(message.entryId));
}

export function removeRequest(home: HomeData, source: HomeMessage) {
  home.messages = home.messages.filter(item => item.id !== source.id);
  for (const item of home.messages) if (item.replyToId === source.id) { delete item.replyToId; item.prompt = item.text; }
  home.entries = home.entries.filter(item => item.id !== source.entryId);
}

export async function requestReceipt(tx: Tx, conversationId: number, source: HomeMessage) {
  if (source.submissionId === undefined) return;
  const receipt = await tx.submissionByRequest(conversationId as ConversationId, source.requestId || source.id);
  if (receipt?.id === source.submissionId) return receipt;
}

// Application task IDs are message IDs. They stay stable across a stopped task's new execution attempt.
export async function dispatchMessage(app: Agent, source: HomeMessage, sessionId: string, context: Context): Promise<DispatchDecision> {
  const earlier = new Set(app.state.home.messages.slice(0, app.state.home.messages.findIndex(message => message.id === source.id)).map(message => message.id));
  const active = app.snapshot().turns.filter(turn => turn.sessionId === sessionId && earlier.has(turn.sourceId!));
  if (source.mode === "steer") {
    const target = active.find(turn => turn.sourceId === source.editOfId);
    if (!target) throw new Error("There is no active task to revise");
    return { action: "revise", targetId: target.sourceId! };
  }
  if (!active.length) return { action: "start", dependsOn: [] };
  let accepted: DispatchDecision | undefined;
  const choose = defineTool({ name: "dispatch_message", description: "Choose how this message relates to the listed unfinished tasks. Reference only their exact task IDs.",
    parameters: Type.Object({ action: Type.Union([Type.Literal("start"), Type.Literal("revise"), Type.Literal("cancel")]),
      dependsOn: Type.Optional(Type.Array(Type.String())), targetId: Type.Optional(Type.String()) }, { additionalProperties: false }),
    execute: async args => {
      if (accepted) return { output: [{ type: "text" as const, text: "Dispatch decision already accepted" }] };
      try {
        const ids = new Set(active.map(turn => turn.sourceId));
        if (args.action === "start") {
          const dependsOn = [...new Set(args.dependsOn || [])];
          if (dependsOn.some(id => !ids.has(id))) throw new Error("Dependencies must be listed unfinished task IDs");
          accepted = { action: "start", dependsOn };
        } else {
          if (!args.targetId || !ids.has(args.targetId)) throw new Error("Choose a listed unfinished target task ID");
          if (args.dependsOn?.length) throw new Error("Revisions and cancellations cannot add dependencies");
          accepted = { action: args.action, targetId: args.targetId };
        }
        return { output: [{ type: "text" as const, text: "Dispatch decision accepted" }] };
      } catch (error) { return { output: [{ type: "text" as const, text: String(error) }], isError: true }; }
    } });
  const record = app.state.home.sessions.find(item => item.id === sessionId)!;
  await app.pi.utility("dispatcher", JSON.stringify({
    recent: app.state.transcript(sessionId).slice(-12),
    tasks: active.map(turn => ({ taskId: turn.sourceId, text: turn.text, status: turn.status,
      dependsOn: app.state.home.messages.find(item => item.id === turn.sourceId)?.dependsOn || [] })),
    message: source.prompt || source.text,
  }), record.cwd, [choose], () => accepted ? JSON.stringify(accepted) : undefined, context, record.provider);
  if (!accepted) throw new Error("Dispatcher did not choose a task relationship");
  return accepted;
}

async function attempt(tx: Tx, input: Input, taskId: TaskId) {
  const home = await tx.doc(HomeDoc);
  const source = home.messages.find(item => item.id === input.sourceId);
  const session = home.sessions.find(item => item.id === input.sessionId);
  if (!source || !session || source.workTaskId !== taskId) return;
  const receipt = await requestReceipt(tx, session.conversationId, source);
  if (receipt) return { home, source, session, receipt };
}

export function requestTask(getApp: () => Agent) {
  async function fail(runtime: Runtime, input: Input, error: unknown, context: Context) {
    if (context.abortSignal?.aborted) throw error;
    const message = error instanceof Error ? error.message : String(error);
    await runtime.commit(async tx => {
      const current = await attempt(tx, input, runtime.taskId);
      if (current) tx.settleSubmission(current.receipt.id, { status: "unanswered", reason: "failed", detail: message });
      return { status: "terminal", outcome: { status: "failed", error: { message } } };
    }, context);
  }
  return defineTask<Input, WorkState, null>({ name: "agent.request", version: 1, initial: () => ({ phase: "ready" }), phases: {
    ready: async (task, runtime, context) => {
      try {
        await runtime.commit(async tx => {
          const active = await attempt(tx, task.input, runtime.taskId);
          if (active?.receipt.status !== "queued") return done();
          const { home, source: current, session, receipt } = active;
          if (session.paused || current.stopped || current.withdrawn || current.replacedBy) return done();
          const waiting: TaskId[] = [];
          if (current.waitForRunId !== undefined) {
            const replaced = await tx.task(current.waitForRunId as TaskId);
            if (replaced && replaced.state.status !== "terminal") waiting.push(replaced.id);
          }
          // Read the dependency graph and its receipts on the commit line. A concurrent revision cannot change
          // the edges between checking prerequisites and starting this task.
          for (const id of current.dependsOn || []) {
            const dependency = home.messages.find(item => item.id === id);
            if (!dependency) throw new Error(`Prerequisite task ${id} was removed`);
            if (dependency.stopped) return done();
            const receipt = await tx.submissionByRequest(session.conversationId as ConversationId, dependency.requestId || dependency.id);
            if (receipt?.status === "done") continue;
            if (receipt?.status === "unanswered") throw new Error(`Prerequisite task ${id} did not complete: ${receipt.detail || receipt.reason}`);
            if (dependency.workTaskId === undefined) throw new Error(`Prerequisite task ${id} has no execution`);
            const previous = await tx.task(dependency.workTaskId as TaskId);
            if (!previous || previous.state.status === "terminal") throw new Error(`Prerequisite task ${id} did not produce a result`);
            waiting.push(previous.id);
          }
          if (waiting.length) return { status: "waiting", checkpoint: { phase: "ready" }, on: [...new Set(waiting)], policy: "allSettled" };
          const input = await tx.appendEntry(UserEntry, session.conversationId as ConversationId, { model: [{ role: "user", content: current.prompt || current.text, timestamp: Date.now() }] });
          tx.placeSubmission(receipt.id, input.id);
          return { status: "running", checkpoint: { phase: "fork", entryId: input.id, cwd: session.cwd } };
        }, context);
      } catch (error) { await fail(runtime, task.input, error, context); }
    },
    fork: async (task, runtime, context) => {
      try {
        const app = getApp();
        const session = app.state.home.sessions.find(item => item.id === task.input.sessionId)!;
        const conversation = (await app.pi.harness.conversation(session.conversationId as ConversationId, context))!;
        const model = await app.pi.availableModel((await conversation.agent(context)).model);
        await runtime.commit(async tx => {
          const active = await attempt(tx, task.input, runtime.taskId);
          if (active?.receipt.status !== "placed") return done();
          const { source, session: record, receipt } = active;
          if (source.replacedBy || source.withdrawn || source.stopped || record.paused) {
            tx.settleSubmission(receipt.id, { status: "unanswered", reason: source.replacedBy ? "superseded" : "aborted" });
            return done();
          }
          // Fork only committed history; the input was placed in the previous durable phase.
          const execution = await tx.forkConversation(record.conversationId as ConversationId, task.state.checkpoint.entryId as EntryId,
            { ownership: { kind: "task", taskId: runtime.taskId } });
          await configure(tx, execution.id, { model });
          source.executionId = execution.id;
          return { status: "running", checkpoint: { phase: "execute", conversationId: execution.id, cwd: task.state.checkpoint.cwd } };
        }, context);
      } catch (error) { await fail(runtime, task.input, error, context); }
    },
    execute: async (task, runtime, context) => {
      const app = getApp();
      try {
        const source = await app.pi.harness.commit(async tx => {
          const active = await attempt(tx, task.input, runtime.taskId);
          if (active?.receipt.status !== "placed") return;
          const { source } = active;
          const objective = source.goal
            ? "This is a persistent goal. Continue until verified or blocked on user input. Keep working_notes current and report any remaining gaps.\n\n"
            : "";
          return { requestId: source.requestId || source.id, prompt: objective + (source.prompt || source.text) };
        }, context);
        if (!source) { await runtime.commit(done, context); return; }
        const execution = (await runtime.conversation(task.state.checkpoint.conversationId as ConversationId, context))!;
        await app.state.observe(execution.id);
        const submission = await execution.submit({ type: "input", requestId: `execute:${source.requestId}`,
          content: `Execute only the assigned user request below. Earlier unfinished requests in the history belong to other tasks; do not execute or assume their results. Required prerequisites have completed and their answers are in the history. Plan and delegate within this task as needed, verify the result, and return the final answer for this request.\n\n${source.prompt}` }, context);
        // This invocation waits without occupying a model slot or the visible conversation. The saved phase and
        // request ID resume the same submission after restart; completion atomically publishes one result event.
        const result = await submission.wait(context);
        await execution.waitForIdle(context);
        if (result.status !== "done" || result.type !== "input") throw new Error(result.status === "unanswered" ? String(result.detail || result.reason) : "Task returned no answer");
        const answer = await app.pi.harness.commit(tx => tx.entry(result.answer), context);
        const message = answer?.model?.[0];
        if (message?.role !== "assistant" || !agentText(message)) throw new Error("Task returned no final reply");
        const conversation = (await app.pi.harness.conversation(execution.id, context))!;
        const agent = await conversation.agent(context);
        await runtime.commit(async tx => {
          const active = await attempt(tx, task.input, runtime.taskId);
          if (active?.receipt.status !== "placed") return done();
          const { source: current, session: record, receipt } = active;
          if (current.replacedBy || current.stopped || record.paused) {
            tx.settleSubmission(receipt.id, { status: "unanswered", reason: current.replacedBy ? "superseded" : "aborted", detail: current.replacedBy ? "Replaced by a newer request" : "Stopped" });
            return done();
          }
          const published = await tx.appendEntry(record.conversationId as ConversationId, { kind: "agent.result", data: { sourceId: current.id, taskId: runtime.taskId },
            model: [{ ...message, timestamp: Date.now(), content: message.content.filter(part => part.type === "text") }] });
          tx.settleSubmission(receipt.id, { status: "done", answer: published.id });
          if (agent.cwd && agent.cwd !== task.state.checkpoint.cwd && record.cwd === task.state.checkpoint.cwd) {
            record.cwd = agent.cwd;
            await configure(tx, record.conversationId as ConversationId, { cwd: agent.cwd });
          }
          return done();
        }, context);
      } catch (error) { await fail(runtime, task.input, error, context); }
      finally { await app.state.forget(task.state.checkpoint.conversationId); }
    },
  }, abort: async (task, runtime, context) => {
    await runtime.commit(async tx => {
      const current = await attempt(tx, task.input, runtime.taskId);
      // Stop preserves tasks that have not started; Continue recreates their execution attempts together.
      if (current && !current.source.stopped) {
        const { source, session, receipt } = current;
        if (receipt.status !== "queued" || !session.paused) tx.settleSubmission(receipt.id, { status: "unanswered", reason: source.replacedBy ? "superseded" : "aborted", ...(source.replacedBy && { detail: "Replaced by a newer request" }) });
      }
      return { status: "terminal", outcome: { status: "aborted" } };
    }, context);
  } });
}

export async function enqueueRequest(tx: Tx, work: ReturnType<typeof requestTask>, source: HomeMessage, sessionId: string) {
  const home = await tx.doc(HomeDoc);
  const record = home.sessions.find(item => item.id === sessionId)!;
  const receipt = await tx.createSubmission({ conversationId: record.conversationId as ConversationId, type: "input", status: "queued", requestId: source.requestId || source.id });
  source.submissionId = receipt.id;
  if (!record.paused) await enqueueWork(tx, work, source, record);
}

export async function enqueueWork(tx: Tx, work: ReturnType<typeof requestTask>, source: HomeMessage, session: { id: string; conversationId: number }) {
  source.workTaskId = await tx.createTask(work, { sourceId: source.id, sessionId: session.id }, { conversationId: session.conversationId as ConversationId, ownership: { kind: "conversation" } });
}

export async function cancelTask(harness: Harness, id: number | undefined, context = BACKGROUND_CONTEXT) {
  if (id === undefined) return;
  await harness.abortTask(id as TaskId, context);
  await harness.waitForTask(id as TaskId, context);
}

