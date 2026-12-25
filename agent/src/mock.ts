import { randomUUID } from "node:crypto";
import { setTimeout as delay } from "node:timers/promises";
import { lazyStream, type Models, type AssistantMessage, type ToolCall, type TextContent } from "@earendil-works/pi-ai";
import type { PiOptions } from "./pi.ts";

const model = { provider: "mock", id: "local", api: "openai-responses", contextWindow: 1000000, maxTokens: 4096 };
const call = (name: string, args: object): ToolCall => ({ type: "toolCall", id: randomUUID(), name, arguments: { ...args } });

const streamSimple: Models["streamSimple"] = (selected, transcript, options) => lazyStream(selected, async () => (async function* () {
  const names = (transcript.tools || transcript.messages.flatMap(message => message.role === "system" ? message.toolsAdded || [] : [])).map(tool => tool.name);
  const input = String(transcript.messages.filter(message => message.role === "user").at(-1)?.content || "");
  const request = input.split("within this task as needed, verify the result, and return the final answer for this request.\n\n").at(-1)!;
  const results = transcript.messages.filter(message => message.role === "toolResult");
  let part: ToolCall | TextContent;
  if (!names.length && input.startsWith('{"conversation":')) {
    part = { type: "text", text: "Show me the details" };
  } else if (names.includes("route_home")) {
    const recent = JSON.parse(input.match(/Recent saved conversations: (.*)\nRecent Home exchanges/)![1]);
    part = call("route_home", { mode: "continue", sessionId: recent[0].id });
  } else if (names.includes("dispatch_message")) {
    const { message, tasks } = JSON.parse(input);
    part = call("dispatch_message", { action: "start", dependsOn: /^after /i.test(message) ? [tasks[0].taskId] : [] });
  } else if (request === "approval" && !results.length) {
    part = call("delegate", { task: "mock permission" });
  } else if (request === "mock permission" && !results.length) {
    part = call("computer_use", { title: "Allow mock computer access?", code: "void 0" });
  } else if (/^delegate /i.test(request) && !results.length) {
    part = call("delegate", { task: request.slice(9) });
  } else if (results.at(-1)?.toolName === "delegate") {
    const value = results.at(-1)!.content[0];
    part = call("delegate_result", { delegationId: JSON.parse(value.type === "text" ? value.text : "").delegationId });
  } else {
    await delay(/^slow /i.test(request) ? 12000 : 350, undefined, { signal: options?.signal });
    const result = results.at(-1)?.content[0];
    const answer = result?.type === "text" ? results.at(-1)?.toolName === "computer_use" ? result.text : JSON.parse(result.text).text : request;
    part = { type: "text", text: result ? "Worker returned " + answer : "Received “" + answer.slice(0, 500) + "”" };
  }
  const message: AssistantMessage = { role: "assistant", content: [part], api: model.api, provider: model.provider, model: model.id,
    usage: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, totalTokens: 0, cost: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 } },
    stopReason: part.type === "toolCall" ? "toolUse" : "stop", timestamp: Date.now() };
  yield { type: "done", reason: part.type === "toolCall" ? "toolUse" as const : "stop" as const, message };
})());

export const fixture: PiOptions = {
  model: { provider: model.provider, modelId: model.id },
  models: { getAuth: async () => undefined, getModel: () => model, streamSimple } as unknown as Models,
};
