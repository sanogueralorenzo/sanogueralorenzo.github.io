import { randomUUID } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import type { Agent } from "./agent.ts";
import { destination } from "./config.ts";
import type { Source, EntryStatus } from "./state.ts";

export type Exchange = {
  id: string; text: string; answer: string; status: EntryStatus | "approval";
  quote?: string; file?: string; goal?: boolean; origin?: string; waiting?: string;
};

export function exchanges(app: Agent) {
  const { messages, entries } = app.snapshot();
  const byId = new Map(entries.map(entry => [entry.id, entry]));
  const progress = new Map(app.progress().map(update => [update.sourceId, update.text]));
  const quotes = new Map(messages.map(item => [item.id, item.text]));
  for (const entry of entries) for (const update of entry.updates) quotes.set(update.id, update.text);
  const status = new Map(entries.map(entry => [entry.sourceId, entry.status]));
  const rows: Exchange[] = messages.flatMap(message => {
    const entry = byId.get(message.entryId!);
    if (!entry || message.withdrawn) return [];
    const { id, text, file, goal, origin } = message;
    const update = entry.updates.find(item => item.sourceId === id);
    const quote = quotes.get(message.replyToId || message.editOfId || "")?.slice(0, 180);
    const dependency = message.dependsOn?.find(id => status.get(id) !== "ready");
    const visible = message.scope ? text.split("\nRequest:\n").at(-1)! : text;
    return [{ id, text: visible, file, goal, origin, quote, status: entry.status,
      waiting: dependency ? "Waiting for " + quotes.get(dependency)?.slice(0, 80) : undefined,
      answer: entry.status === "interrupted" ? "" : update?.text || progress.get(id) || "" }];
  });
  for (const [id, approval] of app.pi.approvals.pending) {
    rows.push({ id, text: approval.text, status: "approval", answer: "", origin: "Computer use" });
  }
  return rows;
}

function attachment(app: Agent, shared: unknown) {
  if (!shared || typeof shared !== "object") throw new Error("Invalid attachment");
  const { name, type, data } = shared as Record<string, unknown>;
  if (typeof name !== "string" || !name.trim() || typeof data !== "string" || typeof type !== "string" ||
      !/^(image\/(png|jpeg|webp)|application\/(pdf|vnd.openxmlformats-officedocument.wordprocessingml.document)|(?:text|audio|video)\/[a-z0-9.+-]+)$/.test(type))
    throw new Error("Unsupported attachment");
  const bytes = Buffer.from(data, "base64");
  const limit = /^(audio|video)\//.test(type) ? 24 : 6;
  if (!bytes.length || bytes.length > limit * 1024 * 1024) throw new Error("Empty or oversized attachment");
  const folder = join(app.dataDir, "shared");
  mkdirSync(folder, { recursive: true, mode: 0o700 });
  const file = name.replace(/[^\p{L}\p{N}. _-]/gu, "_").slice(-60);
  const path = join(folder, randomUUID() + "-" + file);
  writeFileSync(path, bytes, { flag: "wx", mode: 0o600 });
  return { file, path };
}

export function input(value: unknown, limit = 30000) {
  if (typeof value !== "string" || !value.trim() || value.length > limit) throw new Error("Enter a message up to " + limit + " characters");
  return value.trim();
}

export async function send(app: Agent, request: Record<string, unknown>, external?: Source) {
  const id = input(request.request, 64);
  if (!/^[a-f0-9-]{36}$/.test(id)) throw new Error("Invalid request identifier");
  const raw = input(request.text, external?.scope ? 262144 : 30000);
  const existing = app.state.home.messages.find(item => item.id === id);
  if (existing) {
    if (existing.text !== raw || existing.scope !== external?.scope) throw new Error("This request ID is in use");
    return;
  }
  const target = request.key ? app.snapshot().entries.find(entry => entry.sourceId === request.key) : undefined;
  if (request.key && !target?.sessionId) throw new Error("Request unavailable");
  const { text: requestText, ...route } = target || external?.scope ? { text: raw } : destination(raw);
  const goal = /^\/goal\s+\S/.test(requestText);
  const shared = request.shared ? attachment(app, request.shared) : undefined;
  const text = goal ? requestText.replace(/^\/goal\s+/, "") : requestText;
  const prompt = [
    text, shared && "Inspect the attached file at " + shared.path,
  ].filter(Boolean).join("\n\n");
  const details: Source = { ...route, ...external, ...(goal && { goal }), ...(shared && { file: shared.file }),
    ...(prompt !== raw && { prompt }) };
  if (target?.sessionId) {
    const steer = request.steer === true;
    const reply = target.updates.find(update => update.kind === "result");
    if (!steer && !reply) throw new Error("That reply is no longer available");
    await app.submitSession(target.sessionId, raw, steer ? "steer" : "followUp", {
      ...details, id, ...(steer ? { editOfId: target.sourceId } : { replyToId: reply!.id }),
    });
  } else await app.submitHome(raw, id, details);
}

export async function intervene(app: Agent, action: unknown, id: string) {
  if (action === "allow" || action === "decline") {
    const approval = app.pi.approvals.pending.get(id);
    if (!approval) throw new Error("This request was already handled.");
    approval.answer(action === "allow");
    return {};
  }
  const item = app.snapshot().entries.find(entry => entry.sourceId === id);
  if (!item) throw new Error("Request unavailable");
  switch (action) {
    case "remove": {
      if (!item.sessionId) throw new Error("Request unavailable");
      await app.dequeue(item.sessionId, id);
      break;
    }
    case "stop": await app.interrupt(id); break;
    case "resume": await app.continueRequest(id); break;
    case "retry": {
      if (item.status !== "failed") throw new Error("Only failed requests can be retried");
      const { text, prompt, directory, provider, scope, origin, file, goal } = app.state.home.messages.find(m => m.id === id)!;
      const details = JSON.parse(JSON.stringify({ prompt, directory, provider, scope, origin, file, goal }));
      if (item.sessionId) await app.submitSession(item.sessionId, text, "followUp", details);
      else await app.submitHome(text, randomUUID(), details);
      break;
    }
    case "suggest": {
      const reply = item.updates.find(update => update.kind === "result");
      if (!reply || !item.sessionId) throw new Error("Reply unavailable");
      const result = await app.suggestion(item.sessionId, reply.id);
      return { text: result.text || "" };
    }
    default: throw new Error("Unknown action");
  }
  return {};
}
