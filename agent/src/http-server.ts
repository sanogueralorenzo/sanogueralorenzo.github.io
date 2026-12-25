import { createReadStream, statSync } from "node:fs";
import { extname, join } from "node:path";
import { hostname } from "node:os";
import type { IncomingMessage, RequestListener, ServerResponse } from "node:http";
import type { Agent } from "./agent.ts";
import { allowed, invite, pair, revoke } from "./access.ts";
import { exchanges, input, intervene, send } from "./conversation.ts";
import { dictate } from "./dictation.ts";
import { deviceLink } from "./tailnet.ts";
import { resolveWorkingDirectory } from "./working-directory.ts";

const web = join(import.meta.dirname, "../client/shared/build/dist/wasmJs/productionExecutable");
const types = new Map(Object.entries({ ".html": "text/html", ".js": "text/javascript", ".svg": "image/svg+xml",
  ".wasm": "application/wasm", ".ttf": "font/ttf", ".otf": "font/otf", ".xml": "application/xml" }));

function asset(path: string, res: ServerResponse) {
  const file = path === "/" ? "index.html" : path.slice(1);
  const mime = types.get(extname(file));
  if (!mime || !/^[\w./-]+$/.test(file) || file.includes("..")) return res.writeHead(404).end();
  const location = join(web, file);
  const stat = statSync(location, { throwIfNoEntry: false });
  if (!stat?.isFile()) return res.writeHead(404).end("Build the Agent web client first.");
  res.writeHead(200, { "content-type": mime, "content-length": stat.size, "x-frame-options": "DENY",
    "referrer-policy": "no-referrer", "cache-control": "no-cache" });
  createReadStream(location).on("error", () => res.destroy()).pipe(res);
}

async function body(req: IncomingMessage, limit: number) {
  const parts: Buffer[] = [];
  let size = 0;
  for await (const chunk of req) {
    size += chunk.length;
    if (size > limit) throw new Error("Request too large");
    parts.push(chunk);
  }
  return Buffer.concat(parts);
}

function watch(app: Agent, res: ServerResponse, token: string | undefined, key?: string, origin?: string) {
  let last = new Map<string, string>();
  let timer: NodeJS.Timeout | undefined;
  let first = true;
  res.writeHead(200, { "content-type": "application/x-ndjson", "cache-control": "no-store", "x-accel-buffering": "no" });
  const push = (value: unknown) => {
    if (res.destroyed || res.writableEnded) return;
    if (token !== undefined && !allowed(token)) return res.end();
    if (res.writableNeedDrain) return res.destroy();
    res.write(value ? JSON.stringify(value) + "\n" : "\n");
  };
  const publish = () => {
    timer = undefined;
    const rows = exchanges(app);
    if (key) {
      const item = rows.find(row => row.id === key);
      if (item && ["working", "queued", "routing"].includes(item.status)) return;
      const outcome = item?.status === "approval" ? "approval" : item?.status === "ready" ? "finished" : item?.status === "failed" ? "error" : "";
      push(outcome ? { event: key + ":" + outcome, outcome, preview: origin ? item!.answer : (item!.answer || item!.text).slice(0, 240) } : {});
      res.end();
      return;
    }
    const next = new Map(rows.map(row => [row.id, JSON.stringify(row)]));
    const items = rows.filter(row => last.get(row.id) !== next.get(row.id));
    const removed = [...last.keys()].filter(id => !next.has(id));
    if (first || items.length || removed.length) push({ watching: true, items, removed,
      ...(first && { reset: true, computer: hostname() }) });
    last = next;
    first = false;
  };
  const unsubscribe = app.subscribe(() => { timer ||= setTimeout(publish, 65); });
  const heartbeat = setInterval(() => push(null), 20000);
  res.once("close", () => {
    clearTimeout(timer);
    clearInterval(heartbeat);
    unsubscribe();
    if (key && origin && origin !== "Voice" && !res.writableEnded) void app.interrupt(key).catch(console.error);
  });
  publish();
}

export function handler(app: Agent, local: boolean, mock: boolean): RequestListener {
  return async (req, res) => {
    const json = (value: unknown, status = 200) => {
      res.writeHead(status, { "content-type": "application/json", "cache-control": "no-store" });
      res.end(JSON.stringify(value));
    };
    try {
      const path = new URL(req.url || "/", "http://localhost").pathname;
      if (req.method === "GET" && path === "/health") return json({ ready: true });
      if (req.method === "GET" && !local) { asset(path, res); return; }
      if (req.method !== "POST" || !["/api", "/dictate"].includes(path)) return json({ error: "Not found" }, 404);
      if (req.headers.origin && new URL(req.headers.origin).host !== req.headers.host) return json({ error: "Origin denied" }, 403);
      const token = local ? undefined : req.headers.authorization?.match(/^Bearer ([\w-]+)$/)?.[1] || "";
      const authorized = local || allowed(token!);
      const mime = req.headers["content-type"]?.split(";")[0];
      if (path === "/api" && mime !== "application/json") throw new Error("JSON required");
      const bytes = await body(req, authorized ? 34 * 1024 * 1024 : 1024);
      const request = path === "/api" ? JSON.parse(bytes.toString()) : {};
      const { action, key } = request;
      if (action === "pair") return json({ token: pair(input(request.code)) });
      if (!authorized) return json({ error: "This device was disconnected. Pair it again." }, 401);
      if (path === "/dictate") return json(mock ? { text: "Mock dictation" } : await dictate(bytes, mime || ""));
      if (local && action === "invite") {
        const code = invite();
        return json({ link: request.tailscale ? deviceLink(code) : appAddress() + "/#" + code });
      }
      if (local && action === "revoke") { revoke(); return json({}); }
      if (action === "disconnect" && token) { revoke(token); return json({}); }
      if (action === "watch" || action === "attention") return watch(app, res, token, action === "attention" ? input(key) : undefined);
      if (action === "receipt") {
        if (!app.state.home.messages.some(message => message.id === key)) throw new Error("Delivery unconfirmed. Retry your draft.");
        return json({});
      }
      if (action === "send") {
        if (local && request.voice) {
          await send(app, request, { origin: "Voice" });
          return watch(app, res, token, request.request, "Voice");
        }
        await send(app, request);
        return json({});
      }
      if (local && action === "integration") {
        const origin = request.origin === "GitHub" ? "GitHub" : "Slack";
        const scope = origin + ":" + input(request.scope, 200);
        const provider = request.provider === "claude" ? "anthropic" : request.provider === "codex" ? "openai" : undefined;
        await send(app, request, { origin, scope, ...(provider && { provider }), directory: resolveWorkingDirectory(input(request.cwd), app.cwd) });
        if (res.destroyed) return await app.interrupt(request.request);
        return watch(app, res, token, request.request, origin);
      }
      return json(await intervene(app, action, input(key)));
    } catch (error) {
      if (res.headersSent) { res.destroy(); return; }
      json({ error: error instanceof Error ? error.message : "Request failed" }, 400);
    }
  };
}

export const port = Number(process.env.AGENT_PORT || 4188);
export const appAddress = () => "http://127.0.0.1:" + port;
