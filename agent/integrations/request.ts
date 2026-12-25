import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";
import { call } from "../src/local.ts";

const [provider, scope = randomUUID()] = process.argv.slice(2);
const text = readFileSync(0, "utf8");
const origin = process.env.AGENT_ORIGIN;
const request = randomUUID();
console.log(JSON.stringify({ type: "session", session_id: scope }));
try {
  const result = await call({ action: "integration", request, text, origin, scope, provider, cwd: process.cwd() });
  if (result.outcome !== "finished") throw new Error("No answer");
  console.log(JSON.stringify({ session_id: scope, author: "Agent", answer: Array.from(result.preview).slice(0, 11900).join("") }));
} catch {
  console.log(JSON.stringify({ error: { code: "command_failed", provider: "Agent" } }));
}
