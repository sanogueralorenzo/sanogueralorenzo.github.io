import { tmpdir } from "node:os";
import { startCli } from "./cli/process.ts";

async function credential(refreshToken: boolean, signal: AbortSignal) {
  const cli = startCli("codex", ["app-server", "--stdio"], tmpdir(), signal);
  try {
    cli.send({ id: 1, method: "initialize", params: { clientInfo: { name: "agent", title: "Agent", version: "1" } } });
    for await (const event of cli.events()) {
      if (event.id === 1) {
        cli.send({ method: "initialized" });
        cli.send({ id: 2, method: "getAuthStatus", params: { includeToken: true, refreshToken } });
      }
      if (event.id === 2) {
        if (event.result?.authMethod === "chatgpt" && event.result.authToken) return event.result.authToken;
        break;
      }
    }
    throw new Error("Sign into Codex with ChatGPT on the host.");
  } finally { await cli.stop(); }
}

export async function dictate(bytes: Buffer, mime: string) {
  const extension = new Map([["audio/mp4", "m4a"], ["audio/webm", "webm"], ["audio/wav", "wav"], ["audio/ogg", "ogg"]]).get(mime);
  if (!extension || !bytes.length) throw new Error("No supported recording received.");
  const signal = AbortSignal.timeout(45000);
  const form = new FormData();
  form.append("file", new Blob([new Uint8Array(bytes)], { type: mime }), "audio." + extension);
  for (const refresh of [false, true]) {
    const token = await credential(refresh, signal);
    const response = await fetch("https://chatgpt.com/backend-api/transcribe", {
      method: "POST", body: form, signal, redirect: "error", headers: { authorization: "Bearer " + token },
    });
    if (response.status === 401) continue;
    if (!response.ok) throw new Error("Dictation failed. Try again.");
    return { text: (await response.json()).text.trim() };
  }
  throw new Error("Sign into Codex again on the host.");
}
