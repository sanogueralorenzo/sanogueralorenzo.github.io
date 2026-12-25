import { randomUUID } from "node:crypto";
import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import { BACKGROUND_CONTEXT } from "@earendil-works/chord/context";
import type { ConversationId, ConversationView, Tx } from "@earendil-works/pi-durable";
import { PiService, type PiOptions } from "./pi.ts";
import { HomeRouter } from "./home-routing.ts";
import { State, now, agentText, type Source, type HomeData, type HomeMessage, type Turn } from "./state.ts";
import { PromptSuggestions } from "./prompt-suggestions.ts";
import { requestTask, requestReceipt, cancelTask, removeRequest, requestsInSession } from "./request-tasks.ts";
import { routingTask, dispatchTask, enqueueDispatch } from "./request-scheduling.ts";
import { RequestControls } from "./request-controls.ts";

const clean = (text: string) => text.replace(/\x1b\[[0-?]*[ -/]*[@-~]/g, "").replace(/[\x00-\x08\x0b-\x1f\x7f]/g, "");
const replyPrompt = (text: string, reply?: { role: string; text: string }) => reply
  ? `In reply to this earlier ${reply.role} message:\n> ${reply.text.slice(0, 2000).replaceAll("\n", "\n> ")}\n\n${text}` : text;

export class Agent {
  readonly dataDir: string;
  readonly cwd: string;
  readonly pi: PiService;
  readonly state: State;
  readonly router: HomeRouter;
  readonly suggestions: PromptSuggestions;
  private readonly db: DatabaseSync;
  readonly work: ReturnType<typeof requestTask>;
  private readonly routing: ReturnType<typeof routingTask>;
  private readonly dispatch: ReturnType<typeof dispatchTask>;
  private readonly rootId: ConversationId;
  private readonly listeners = new Set<() => void>();
  private readonly requestControls: RequestControls;
  private closing?: Promise<void>;
  private constructor(dataDir: string, cwd: string, pi: PiService, db: DatabaseSync, routing: ReturnType<typeof routingTask>, dispatch: ReturnType<typeof dispatchTask>, work: ReturnType<typeof requestTask>, rootId: ConversationId) {
    this.dataDir = dataDir; this.cwd = cwd; this.pi = pi; this.db = db; this.routing = routing; this.dispatch = dispatch; this.work = work; this.rootId = rootId;
    pi.approvals.changed = () => this.publish();
    this.state = new State(pi.harness); this.router = new HomeRouter(this.state, pi, cwd);
    this.requestControls = new RequestControls(this.state, work, dispatch);
    this.suggestions = new PromptSuggestions(pi.models, db, async (sessionId) => {
      const record = this.state.home.sessions.find(session => session.id === sessionId);
      if (!record) return pi.availableModel();
      const conversation = await pi.harness.conversation(record.conversationId as ConversationId, BACKGROUND_CONTEXT);
      return pi.availableModel((await conversation!.agent(BACKGROUND_CONTEXT)).model);
    });
  }
  static async open(dataDir: string, cwd: string, options: PiOptions = {}) {
    let app!: Agent;
    const dispatch = dispatchTask(() => app);
    const routing = routingTask(() => app, dispatch);
    const work = requestTask(() => app);
    const pi = await PiService.open(dataDir, { ...options, tasks: [...(options.tasks || []), routing, dispatch, work] });
    mkdirSync(dataDir, { recursive: true, mode: 0o700 });
    const db = new DatabaseSync(join(dataDir, "suggestions.db"));
    try {
      const root = await pi.harness.root(BACKGROUND_CONTEXT);
      app = new Agent(dataDir, cwd, pi, db, routing, dispatch, work, root.id);
      await app.state.load(() => app.publish());
      for (const record of app.state.home.sessions) {
        if (record.paused) await app.requestControls.finishStop(record.id);
        else for (const source of requestsInSession(app.state.home, record.id))
          if (source.executionId !== undefined && app.snapshot().turns.some(turn => turn.sourceId === source.id)) await app.state.observe(source.executionId);
      }
      for (const source of app.state.home.messages) if (source.stopped) await app.finishInterrupt(source);
      pi.harness.resume();
      return app;
    } catch (error) { db.close(); await pi.close(); throw error; }
  }
  subscribe(listener: () => void) { this.listeners.add(listener); return () => this.listeners.delete(listener); }
  snapshot() { return this.state.data; }
  progress() {
    return this.snapshot().turns.filter((turn) => turn.status === "running").flatMap((turn) => {
      const record = this.state.home.sessions.find((item) => item.id === turn.sessionId)!;
      const source = this.state.home.messages.find(item => item.id === turn.sourceId);
      const text = agentText(this.state.live(source?.executionId ?? record.conversationId)?.generation?.message || {});
      return text ? [{ type: "progress", sourceId: turn.sourceId, text: clean(text) }] : [];
    });
  }
  private publish() { for (const listener of this.listeners) listener(); }
  async submitHome(text: string, id: string = randomUUID(), source: Source = {}) {
    await this.state.change(async (home, tx) => {
      if (home.messages.some((message) => message.id === id)) throw new Error("Request ID already exists");
      home.entries.push({ id: randomUUID(), sourceId: id, title: "", sessionId: null, createdAt: now(), updatedAt: now() });
      const entry = home.entries.at(-1)!;
      home.messages.push({ ...source, id, text, createdAt: now(), entryId: entry.id, status: "routing" });
      await this.route(home, tx, home.messages.at(-1)!);
    });
    this.pi.harness.resume();
    return this.state.home.messages.find((message) => message.id === id)!;
  }
  private async route(home: HomeData, tx: Tx, source: HomeMessage) {
    const taskId = await tx.createTask(this.routing, { sourceId: source.id, ...(home.lastRouteTaskId !== undefined && { after: home.lastRouteTaskId }) }, { conversationId: this.rootId, ownership: { kind: "conversation" } });
    source.taskId = taskId;
    home.lastRouteTaskId = taskId;
  }

  async interrupt(id: string) {
    const source = await this.state.change(async (home, tx) => {
      const message = home.messages.find(item => item.id === id);
      if (!message || message.stopped || message.replacedBy || message.error) return;
      const session = home.entries.find(item => item.id === message.entryId)?.sessionId;
      if (session) {
        const receipt = await requestReceipt(tx, home.sessions.find(item => item.id === session)!.conversationId, message);
        if (receipt?.status === "done" || receipt?.status === "unanswered") return;
        if (receipt) tx.settleSubmission(receipt.id, { status: "unanswered", reason: "aborted" });
      }
      message.stopped = true;
      return { ...message };
    });
    if (source) await this.finishInterrupt(source);
  }

  private async finishInterrupt(source: HomeMessage) {
    await cancelTask(this.pi.harness, source.taskId);
    await cancelTask(this.pi.harness, source.workTaskId);
  }

  async continueRequest(id: string) {
    const source = this.state.home.messages.find(item => item.id === id);
    if (!source) throw new Error("Request unavailable");
    if (source.stopped) await this.finishInterrupt(source);
    const entry = this.snapshot().entries.find(item => item.id === source.entryId)!;
    if (entry.sessionId && source.submissionId !== undefined) return this.resume(entry.id);
    await this.state.change(async (home, tx) => {
      const message = home.messages.find(item => item.id === id)!;
      if (!message.stopped) throw new Error("Task is no longer stopped");
      delete message.stopped;
      if (entry.sessionId) await enqueueDispatch(tx, this.dispatch, message, entry.sessionId);
      else await this.route(home, tx, message);
    });
    this.pi.harness.resume();
  }

  private replyTarget(id: string, sessionId?: string) {
    const data = this.snapshot();
    const message = data.messages.find((item) => item.id === id);
    if (message) { const entry = data.entries.find((item) => item.id === message.entryId); return entry && { entry, sessionId: entry.sessionId, text: message.text, role: "user" }; }
    for (const entry of data.entries) { const update = entry.updates.find((item) => item.id === id); if (update) return { entry, sessionId: entry.sessionId, text: update.text, role: "assistant" }; }
    const reply = sessionId && this.state.transcript(sessionId).find((message) => message.id === id && message.replyable);
    if (reply) return { entry: undefined, sessionId, text: reply.text, role: "assistant" };
  }
  async submitSession(sessionId: string, text: string, mode: "followUp" | "steer" = "followUp", options: Source & { replyToId?: string; editOfId?: string; id?: string; reaction?: "thumbs-up" } = {}) {
    const { replyToId, editOfId, reaction } = options;
    const id = options.id || randomUUID();
    const record = this.snapshot().sessions.find((session) => session.id === sessionId);
    if (!record) throw new Error("Conversation not found");
    if (replyToId && editOfId) throw new Error("Choose Reply or Edit");
    const referenced = replyToId || editOfId ? this.replyTarget((replyToId || editOfId)!, sessionId) : undefined;
    if (replyToId && referenced?.sessionId !== sessionId) throw new Error("Reply target is not in this conversation");
    if (reaction) {
      if (mode !== "followUp" || !replyToId || referenced?.role !== "assistant") throw new Error("React to an assistant reply");
      text = "Yes, go ahead.";
    }
    const running = this.snapshot().turns.filter(turn => turn.sessionId === sessionId);
    const active = editOfId ? running.find(turn => turn.sourceId === editOfId) : running.at(-1);
    if (editOfId && (mode !== "steer" || referenced?.role !== "user" || active?.sourceId !== editOfId)) throw new Error("This message is no longer active. Use Reply for a follow-up.");
    if (editOfId && text === referenced?.text) throw new Error("Change the message before sending a revision");
    const entryId = randomUUID();
    return this.state.change(async (home, tx) => {
      if (reaction && home.messages.some((message) => message.reaction === reaction && message.replyToId === replyToId)) return { reacted: true };
      if (home.messages.some((message) => message.id === id)) throw new Error("Request ID already exists");
      if (!home.entries.some((entry) => entry.id === entryId)) home.entries.push({ id: entryId!, sourceId: id, title: record.title, sessionId, createdAt: now(), updatedAt: now() });
      const message = JSON.parse(JSON.stringify({ ...options, id, text, mode, entryId, status: "routed", createdAt: now(), replyToId, editOfId, reaction,
        prompt: replyPrompt(options.prompt || text, referenced) })) as HomeMessage;
      home.messages.push(message);
      await enqueueDispatch(tx, this.dispatch, home.messages.at(-1)!, sessionId);
      return { turn: { id, sessionId, text, replyToId, status: "queued" } };
    });
  }
  async dequeue(sessionId: string, turnId: string): Promise<{ turn: Turn; message: HomeMessage; removedMessageId: string }> {
    const turn = this.snapshot().turns.find(item => item.id === turnId && item.sessionId === sessionId && item.status === "queued");
    if (!turn) throw new Error("This message has already started or is no longer queued.");
    const source = this.state.home.messages.find(item => item.id === turnId)!;
    // Abort the dispatch task before withdrawing its queued request.
    await cancelTask(this.pi.harness, source.taskId);
    const message = await this.state.change(async (home, tx) => {
      const source = requestsInSession(home, sessionId).find(item => item.id === turnId);
      if (!source || source.withdrawn || source.replacedBy) throw new Error("This message has already started or is no longer queued.");
      const record = home.sessions.find(item => item.id === sessionId)!;
      const receipt = await tx.submissionByRequest(record.conversationId as ConversationId, source.requestId || source.id);
      if (receipt && receipt.status !== "queued") throw new Error("This message has already started or is no longer queued.");
      source.withdrawn = true;
      if (receipt) tx.settleSubmission(receipt.id, { status: "unanswered", reason: "withdrawn" });
      return JSON.parse(JSON.stringify(source)) as HomeMessage;
    });
    await cancelTask(this.pi.harness, message.workTaskId);
    await this.state.change(home => removeRequest(home, message));
    return { turn, message, removedMessageId: turnId };
  }
  stop(sessionId: string) { return this.requestControls.stop(sessionId); }
  resume(entryId: string) { return this.requestControls.resume(entryId); }

  transcript(sessionId: string, view?: ConversationView) {
    const session = this.snapshot().sessions.find((session) => session.id === sessionId);
    if (!session) throw new Error("Conversation not found");
    return { session, messages: this.state.transcript(sessionId, view), queue: this.snapshot().turns.filter((turn) => turn.sessionId === sessionId),
      streaming: this.progress().filter(item => this.snapshot().turns.some(turn => turn.sourceId === item.sourceId && turn.sessionId === sessionId)).map(item => item.text).join("\n\n") };
  }
  async suggestion(sessionId: string, replyId: string) {
    const current = () => {
      const record = this.snapshot().sessions.find((session) => session.id === sessionId);
      if (!record) throw new Error("Conversation not found");
      if (record.status !== "idle" || this.snapshot().turns.some((turn) => turn.sessionId === sessionId)) return null;
      const messages = this.state.transcript(sessionId);
      return messages.at(-1)?.id === replyId && messages.at(-1)?.completed ? messages : null;
    };
    const messages = current();
    if (!messages) return { text: null };
    const text = await this.suggestions.get(sessionId, replyId, messages.filter((message) => message.role === "user" || message.completed));
    return { text: current() ? text : null };
  }
  shutdown() {
    return this.closing ||= (async () => {
      await this.suggestions.close();
      await this.pi.close();
      await this.state.close();
      this.db.close();
    })();
  }
}
