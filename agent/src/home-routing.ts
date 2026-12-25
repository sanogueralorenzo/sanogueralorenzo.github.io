import type { Context } from "@earendil-works/chord";
import { Type } from "typebox";
import { homedir } from "node:os";
import { defineTool } from "@earendil-works/pi-durable";
import type { PiService } from "./pi.ts";
import type { HomeEntry, HomeMessage, State } from "./state.ts";
import { resolveWorkingDirectory } from "./working-directory.ts";

export type Route = { mode: "start"; title: string; cwd?: string } | { mode: "continue"; sessionId: string };

function parseRoute(value: unknown, allowed: Set<string>): Route {
  if (!value || typeof value !== "object") throw new Error("Submit one Home destination");
  const route = value as Record<string, unknown>;
  if (route.mode === "start") {
    if (route.sessionId) throw new Error("New work cannot use a saved session ID");
    if (typeof route.title !== "string" || !route.title.trim()) throw new Error("New work needs a title");
    if (route.cwd !== undefined && typeof route.cwd !== "string") throw new Error("Project directory must be a string");
    return { mode: "start", title: route.title, cwd: route.cwd as string | undefined };
  }
  if (route.mode === "continue") {
    if (typeof route.sessionId !== "string" || !allowed.has(route.sessionId))
      throw new Error("Continue with an exact saved session ID from the preview or search result");
    return { mode: "continue", sessionId: route.sessionId };
  }
  throw new Error("Choose start or continue");
}

export class HomeRouter {
  private readonly state: State;
  private readonly pi: PiService;
  private readonly cwd: string;
  constructor(state: State, pi: PiService, cwd: string) {
    this.state = state;
    this.pi = pi;
    this.cwd = cwd;
  }

  async discover(message: HomeMessage, context: Context): Promise<Route> {
    const directory = message.directory && resolveWorkingDirectory(message.directory, this.cwd);
    const data = this.state.data;
    const eligible = data.sessions.filter(item => {
      if (item.scope !== message.scope || (directory && item.cwd !== directory)) return false;
      if (message.provider?.includes(":") || item.provider?.includes(":")) return message.provider === item.provider;
      return !item.provider || !message.provider || message.provider === item.provider;
    });
    const allowed = new Set(eligible.map(item => item.id));
    if (message.scope && eligible.length) return { mode: "continue", sessionId: eligible.at(-1)!.id };
    if (!eligible.length) {
      return { mode: "start", cwd: directory || undefined, title: message.text.trim().replace(/\s+/g, " ").slice(0, 100) };
    }
    const entries = new Map(data.entries.map(entry => [entry.id, entry]));
    const grouped = Map.groupBy(data.entries, entry => entry.sessionId);
    const inputs = Map.groupBy(data.messages, item => item.entryId);
    const recentExchanges = data.messages
      .slice(0, data.messages.findIndex(item => item.id === message.id))
      .filter(item => !item.withdrawn && allowed.has(entries.get(item.entryId!)?.sessionId || "")).slice(-6)
      .map((previous) => {
        const entry = entries.get(previous.entryId!);
        const reply = entry?.updates.filter((update) => update.kind !== "progress" &&
          (update.sourceId || entry.sourceId) === previous.id && update.createdAt <= message.createdAt).at(-1);
        return { createdAt: previous.createdAt, sessionId: entry?.sessionId, request: previous.text.slice(0, 1000), reply: reply?.text.slice(0, 1000) };
      });
    const requests = (entry: HomeEntry) => (inputs.get(entry.id) || []).map((item) => item.text);
    const sessions = eligible.map((session) => {
      const related = (grouped.get(session.id) || [])
        .sort((a, b) => b.updatedAt.localeCompare(a.updatedAt));
      return { id: session.id, title: session.title, status: session.status, cwd: session.cwd,
        updatedAt: related[0]?.updatedAt || session.createdAt,
        recent: related.slice(0, 2).map((entry) => ({ request: (requests(entry).at(-1) || "").slice(0, 200), lastUpdate: entry.updates.at(-1)?.text.slice(0, 200) })) };
    }).sort((a, b) => b.updatedAt.localeCompare(a.updatedAt));
    const findConversations = defineTool({
      name: "find_conversations",
      description: "Find older saved conversations by project, title, or message text when the destination is missing from the recent preview.",
      parameters: Type.Object({ query: Type.String() }),
      execute: async (params) => {
        const query = params.query.trim().toLowerCase();
        const words = [...new Set(query.match(/[\p{L}\p{N}._/-]+/gu) || [])].filter((word) => word.length > 2 &&
          !["the", "and", "for", "with", "about", "that", "this", "what", "whether", "resume", "continue"].includes(word));
        const matches = query && words.length ? sessions.map((session) => {
          const related = (grouped.get(session.id) || []);
          const haystack = [session.title, session.cwd, ...related.flatMap((entry) => [...requests(entry), entry.updates.at(-1)?.text || ""])]
            .join(" ").toLowerCase();
          const score = words.filter((word) => haystack.includes(word)).length + (haystack.includes(query) ? words.length : 0);
          return { session, score };
        }).filter(({ score }) => score >= Math.min(2, words.length)).sort((a, b) => b.score - a.score ||
          b.session.updatedAt.localeCompare(a.session.updatedAt)).slice(0, 8).map(({ session }) => session) : [];
        return { output: [{ type: "text" as const, text: JSON.stringify(matches) }], details: undefined };
      },
    });
    const readConversation = defineTool({
      name: "read_conversation",
      description: "Read recent messages of one saved conversation by its listed ID when its preview is ambiguous.",
      parameters: Type.Object({ sessionId: Type.String() }),
      execute: async (params) => {
        const record = eligible.find((item) => item.id === params.sessionId);
        return { output: [{ type: "text" as const, text: record ? JSON.stringify(this.state.transcript(record.id).slice(-12)).slice(0, 12000) : "Conversation not found" }], details: undefined };
      },
    });
    let accepted: Route | undefined;
    const routeHome = defineTool({
      name: "route_home",
      description: "Choose one start or continue destination for the entire Home message. Invalid choices return a reason to correct.",
      parameters: Type.Object({
        mode: Type.Union([Type.Literal("start"), Type.Literal("continue")]),
        title: Type.Optional(Type.String()), sessionId: Type.Optional(Type.String()), cwd: Type.Optional(Type.String()),
      }),
      execute: async (params) => {
        if (accepted) return { output: [{ type: "text" as const, text: "Destination already accepted." }], details: undefined };
        try {
          const route = parseRoute(params, allowed);
          if (directory && route.mode === "start") route.cwd = directory;
          else if (route.mode === "start" && route.cwd !== undefined) route.cwd = resolveWorkingDirectory(route.cwd, this.cwd);
          accepted = route;
          return { output: [{ type: "text" as const, text: "Destination accepted." }], details: undefined };
        } catch (error) {
          const reason = error instanceof Error ? error.message : String(error);
          return { output: [{ type: "text" as const, text: `Invalid destination: ${reason}. Correct it and call route_home again.` }], details: undefined };
        }
      },
    });
    await this.pi.utility("router", `Current workspace: ${this.cwd}\nHome directory: ${homedir()}\nRecent saved conversations: ${JSON.stringify(sessions.slice(0, 12))}\nRecent Home exchanges (oldest first): ${JSON.stringify(recentExchanges.slice(0, -1))}\nMost recent Home exchange: ${JSON.stringify(recentExchanges.at(-1) || null)}\n\nOriginal user message (verbatim):\n${message.text}\n\nCall route_home to submit one destination for the entire message; correct rejected calls until accepted.`,
      this.cwd, [findConversations, readConversation, routeHome], () => accepted ? JSON.stringify(accepted) : undefined, context, message.provider);
    if (!accepted) throw new Error("Router did not choose a destination");
    return accepted;
  }
}
