import { once } from "node:events";
import { createServer, type IncomingMessage, type ServerResponse } from "node:http";
import type { Agent } from "../agent.ts";
import { createAgentServer } from "../http-server.ts";
import { address, host, port, recordService, removeServiceRecord } from "./process.ts";

function unavailable(_req: IncomingMessage, res: ServerResponse) {
  res.writeHead(503).end();
}

export async function serveAgent(instance: string, open: () => Promise<Agent>) {
  const server = createServer(unavailable);
  server.listen(port, host);
  await once(server, "listening");

  let app: Agent | undefined;
  const shutdown = new AbortController();
  const requestShutdown = () => shutdown.abort();
  process.on("SIGINT", requestShutdown);
  process.on("SIGTERM", requestShutdown);

  try {
    recordService(instance, "starting");
    app = await open();
    if (!shutdown.signal.aborted) {
      server.off("request", unavailable);
      createAgentServer(app, server);
      recordService(instance, "running");
      console.log(`Agent is available at ${address}`);
      await new Promise<void>(resolve => shutdown.signal.addEventListener("abort", () => resolve(), { once: true }));
    }
  } finally {
    server.removeAllListeners("request");
    server.on("request", unavailable);
    server.closeAllConnections();
    try {
      try {
        recordService(instance, "stopping");
      } finally {
        await app?.shutdown();
      }
    } finally {
      try {
        removeServiceRecord();
      } finally {
        const closed = server[Symbol.asyncDispose]();
        server.closeAllConnections();
        await closed;
        process.off("SIGINT", requestShutdown);
        process.off("SIGTERM", requestShutdown);
      }
    }
  }
}
