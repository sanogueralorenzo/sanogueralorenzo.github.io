import { existsSync, readFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";

export const dataDir = join(homedir(), ".agent");
export const expand = (path: string) => path === "~" ? homedir() : path.startsWith("~/") ? join(homedir(), path.slice(2)) : resolve(path);

type Instance = { codex?: string; claude?: string; defaultCommand?: string };
type Settings = {
  workspace?: string;
  projects?: Record<string, string>;
  commands?: Record<string, string>;
  instances?: Record<string, Instance>;
  defaultCommand?: string;
};

const file = join(dataDir, "config.json");
export const settings: Settings = existsSync(file) ? JSON.parse(readFileSync(file, "utf8")) : {};
const commands = new Map(Object.entries(settings.commands || {}).map(([key, value]) => [key.toLowerCase(), value]));
const instances = new Map(Object.entries(settings.instances || {}).map(([key, value]) => [key.toLowerCase(), value]));
const projects = new Map(Object.entries(settings.projects || {}).map(([key, value]) => [key.toLowerCase(), value]));

export function destination(input: string) {
  let text = input.trim(), command = "", account = "";
  for (let i = 0; i < 2; i++) {
    const key = text.split(/\s/, 1)[0].toLowerCase();
    if (!command && commands.has(key)) command = key;
    else if (!account && instances.has(key)) account = key;
    else break;
    text = text.slice(key.length).trim();
  }
  if (!text) throw new Error("Include a request after the shortcut");
  const instance = instances.get(account);
  const name = commands.get(command || instance?.defaultCommand || settings.defaultCommand || "");
  const base = name === "codex" ? "openai" : name === "claude" ? "anthropic" : undefined;
  if ((account || command) && (!base || (instance && !(name === "codex" ? instance.codex : instance.claude))))
    throw new Error("That account is unavailable. Check Agent configuration.");
  const provider = account ? base + ":" + account : base;
  const words = text.replace(/https?:\/\/\S+/gi, "").toLowerCase().match(/[\p{L}\p{N}_-]+/gu) || [];
  const alias = words.find(word => projects.has(word));
  return { text, ...(provider && { provider }), ...(alias && { directory: expand(projects.get(alias)!) }) };
}
