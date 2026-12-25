import { request } from "node:http";
import { createInterface } from "node:readline";
import { homedir } from "node:os";
import { join } from "node:path";

export const socket = join(homedir(), ".agent", "agent.sock");

export async function* stream(payload: object, signal?: AbortSignal) {
  const response = await new Promise<import("node:http").IncomingMessage>((resolve, reject) => {
    const req = request({ socketPath: socket, path: "/api", method: "POST", signal,
      headers: { "content-type": "application/json" } }, resolve);
    req.on("error", reject);
    req.end(JSON.stringify(payload));
  });
  try {
    for await (const line of createInterface({ input: response })) {
      if (!line) continue;
      const value = JSON.parse(line);
      if (value.error) throw new Error(value.error);
      yield value;
    }
  } finally { response.destroy(); }
}

export async function call(payload: object) {
  for await (const reply of stream(payload)) return reply;
  throw new Error("Agent disconnected");
}
