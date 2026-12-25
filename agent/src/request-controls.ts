import { randomUUID } from "node:crypto";
import type { ConversationId, SubmissionId, TaskId } from "@earendil-works/pi-durable";
import type { State } from "./state.ts";
import { enqueueDispatch, type dispatchTask } from "./request-scheduling.ts";
import { cancelTask, enqueueRequest, enqueueWork, requestReceipt, requestsInSession, type requestTask } from "./request-tasks.ts";

export class RequestControls {
  private readonly state: State;
  private readonly work: ReturnType<typeof requestTask>;
  private readonly dispatch: ReturnType<typeof dispatchTask>;
  private readonly sessionControls = new Map<string, Promise<unknown>>();

  constructor(state: State, work: ReturnType<typeof requestTask>, dispatch: ReturnType<typeof dispatchTask>) {
    this.state = state;
    this.work = work;
    this.dispatch = dispatch;
  }

  private async controlSession<T>(sessionId: string, action: () => Promise<T>): Promise<T> {
    const previous = this.sessionControls.get(sessionId);
    const pending = previous ? previous.catch(() => {}).then(action) : action();
    this.sessionControls.set(sessionId, pending);
    try { return await pending; }
    finally { if (this.sessionControls.get(sessionId) === pending) this.sessionControls.delete(sessionId); }
  }
  stop(sessionId: string) {
    return this.controlSession(sessionId, async () => {
      if (!this.state.home.sessions.some(item => item.id === sessionId)) throw new Error("Conversation not found");
      if (!this.state.data.turns.some(item => item.sessionId === sessionId)) return false;
      await this.state.change(home => { home.sessions.find(item => item.id === sessionId)!.paused = true; });
      await this.finishStop(sessionId);
      return true;
    });
  }
  async finishStop(sessionId: string) {
    const harness = this.state.harness;
    for (const source of requestsInSession(this.state.home, sessionId)) {
      await cancelTask(harness, source.taskId);
    }
    await Promise.all(requestsInSession(this.state.home, sessionId).map(source => cancelTask(harness, source.workTaskId)));
    await this.state.change(async (home, tx) => {
      const record = home.sessions.find(item => item.id === sessionId)!;
      const messages = requestsInSession(home, sessionId).filter(message => !message.withdrawn && !message.replacedBy);
      const receipts = await Promise.all(messages.map(message => tx.submissionByRequest(record.conversationId as ConversationId, message.requestId || message.id)));
      if (receipts.some(receipt => receipt?.status === "unanswered" && receipt.reason === "aborted")) return;
      const candidate = messages.find((message, index) => receipts[index]?.status === "queued" || (!receipts[index] && message.status === "routed"));
      if (!candidate) { record.paused = false; return; }
      if (candidate.submissionId === undefined) await enqueueRequest(tx, this.work, candidate, sessionId);
      tx.settleSubmission(candidate.submissionId as SubmissionId, { status: "unanswered", reason: "aborted" });
    });
  }
  async resume(entryId: string) {
    const entry = this.state.data.entries.find(item => item.id === entryId);
    if (!entry?.sessionId || entry.status !== "interrupted") throw new Error("This task is not interrupted");
    const sessionId = entry.sessionId;
    const expectedReceipt = this.state.home.messages.find(item => item.id === entry.interruptedSourceId)?.submissionId;
    if (expectedReceipt === undefined) throw new Error("This task is not interrupted");
    await this.controlSession(sessionId, async () => {
      await this.state.change(async (home, tx) => {
        const record = home.sessions.find(item => item.id === sessionId)!;
        const messages = requestsInSession(home, sessionId);
        const source = messages.find(item => item.id === entry.interruptedSourceId);
        if (!source || source.entryId !== entryId || source.submissionId !== expectedReceipt) throw new Error("This task is not interrupted");
        const receipt = await requestReceipt(tx, record.conversationId, source);
        if (receipt?.status !== "unanswered" || receipt.reason !== "aborted") throw new Error("This task is not interrupted");

        const queued = await Promise.all(messages.filter(message =>
          message.id !== source.id && (record.paused || message.dependsOn?.includes(source.id)) && !message.stopped && message.status === "routed" && !message.withdrawn && !message.replacedBy).map(async message => {
          const receipt = await requestReceipt(tx, record.conversationId, message);
          if (message.submissionId !== undefined && receipt?.status !== "queued") return;
          const taskId = receipt ? message.workTaskId : message.taskId;
          const task = taskId === undefined ? undefined : await tx.task(taskId as TaskId);
          if (task && task.state.status !== "terminal") return;
          return { message, dispatch: !receipt };
        }));

        record.paused = false;
        source.requestId = `${source.id}:resume:${randomUUID()}`;
        delete source.stopped;
        delete source.executionId;
        delete source.error;
        if (source.dependsOn === undefined) {
          delete source.submissionId;
          await enqueueDispatch(tx, this.dispatch, source, sessionId);
        } else await enqueueRequest(tx, this.work, source, sessionId);
        for (const item of queued) if (item) {
          if (item.dispatch) await enqueueDispatch(tx, this.dispatch, item.message, sessionId);
          else await enqueueWork(tx, this.work, item.message, record);
        }
      });
      this.state.harness.resume();
    });
  }
}
