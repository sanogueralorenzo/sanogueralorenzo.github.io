import { once } from "node:events";
import { createServer } from "node:http";
import { chmodSync, mkdirSync, readdirSync, rmSync, statSync } from "node:fs";
import { join } from "node:path";
import { homedir } from "node:os";
import { Agent } from "./agent.ts";
import { appAddress, handler, port } from "./http-server.ts";
import { socket } from "./local.ts";
import { settings, dataDir } from "./config.ts";
import { invite } from "./access.ts";
import { listenTailnet } from "./tailnet.ts";
import { resolveWorkingDirectory } from "./working-directory.ts";

function expire() {
  const dir = join(dataDir, "shared");
  mkdirSync(dir, { recursive: true, mode: 0o700 });
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (!entry.isFile() || !/^[a-f0-9-]{36}-/.test(entry.name)) continue;
    const path = join(dir, entry.name);
    if ((statSync(path, { throwIfNoEntry: false })?.mtimeMs || Infinity) < Date.now() - 86400000) rmSync(path);
  }
}

export async function serve(mock: boolean, onBound: () => void) {
  process.umask(0o077);
  const web = createServer((_, res) => res.writeHead(503).end());
  const local = createServer();
  web.listen(port, "127.0.0.1");
  await once(web, "listening");
  const stopped = new AbortController();
  for (const signal of ["SIGINT", "SIGTERM"] as const) process.on(signal, () => stopped.abort());
  let app: Agent | undefined;
  let closeTailnet: (() => void) | undefined;
  let cleanup: NodeJS.Timeout | undefined;
  try {
    onBound();
    const workspace = resolveWorkingDirectory(settings.workspace || "~", homedir());
    app = await Agent.open(dataDir, workspace, mock ? (await import("./mock.ts")).fixture : {});
    if (stopped.signal.aborted) return;
    expire();
    cleanup = setInterval(expire, 3600000);
    rmSync(socket, { force: true });
    local.on("request", handler(app, true, mock));
    local.listen(socket);
    await once(local, "listening");
    chmodSync(socket, 0o600);
    const remote = handler(app, false, mock);
    web.removeAllListeners("request").on("request", remote);
    if (!mock && process.env.AGENT_TAILSCALE === "1") closeTailnet = listenTailnet(remote);
    console.log(mock ? appAddress() + "/#" + invite() : "Agent is available at " + appAddress());
    await new Promise<void>(resolve => stopped.signal.addEventListener("abort", () => resolve(), { once: true }));
  } finally {
    clearInterval(cleanup);
    closeTailnet?.();
    for (const server of [local, web]) { server.close(); server.closeAllConnections(); }
    await app?.shutdown();
  }
}
