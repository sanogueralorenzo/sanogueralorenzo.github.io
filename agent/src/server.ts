import { once } from "node:events";
import { createServer, type IncomingMessage, type ServerResponse } from "node:http";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { Agent } from "./agent.ts";
import { createAgentServer } from "./http-server.ts";

function unavailable(_req: IncomingMessage, res: ServerResponse) {
  res.writeHead(503).end();
}

export async function serve(dataDir: string, host: string, port: number, onBound: () => void) {
  const server = createServer(unavailable);
  server.listen(port, host);
  await once(server, "listening");

  const stopped = new AbortController();
  for (const signal of ["SIGINT", "SIGTERM"] as const) process.on(signal, () => stopped.abort());
  let app: Agent | undefined;
  try {
    onBound();
    const workspace = resolve(fileURLToPath(new URL("../..", import.meta.url)));
    app = await Agent.open(dataDir, workspace);
    if (stopped.signal.aborted) return;
    server.off("request", unavailable);
    createAgentServer(app, server);
    console.log(`Agent is available at http://${host}:${port}`);
    await new Promise<void>(resolve => stopped.signal.addEventListener("abort", () => resolve(), { once: true }));
  } finally {
    server.removeAllListeners("request");
    server.on("request", unavailable);
    server.closeAllConnections();
    await app?.shutdown();
  }
}
