import { spawnSync } from "node:child_process";
import { readFileSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

export const dataDir = join(homedir(), ".agent");
export const logFile = join(dataDir, "service.log");
export const serverEntry = fileURLToPath(new URL("../server.ts", import.meta.url));
export const host = "127.0.0.1";
export const port = 4180;
export const address = `http://${host}:${port}`;

const recordFile = join(dataDir, "service.json");
type State = "starting" | "running" | "stopping";
type Service = { pid: number; instance: string; state: State };

export function validInstance(instance: unknown): instance is string {
  return typeof instance === "string" && /^[a-f0-9]{32}$/.test(instance);
}

export function isAgentProcess({ pid, instance }: Service) {
  const result = spawnSync("ps", ["-ww", "-p", String(pid), "-o", "args="], { encoding: "utf8" });
  if (result.error) throw result.error;
  return result.status === 0 && result.stdout.trimEnd().endsWith(` ${serverEntry} ${instance}`);
}

export function currentService(): Service | undefined {
  let service: Partial<Service> | null;
  try {
    service = JSON.parse(readFileSync(recordFile, "utf8"));
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === "ENOENT" || error instanceof SyntaxError) return;
    throw error;
  }
  if (!service || typeof service.pid !== "number" || !Number.isSafeInteger(service.pid) || service.pid <= 1
    || !validInstance(service.instance)
    || (service.state !== "starting" && service.state !== "running" && service.state !== "stopping")) return;
  const record = { pid: service.pid, instance: service.instance, state: service.state };
  return isAgentProcess(record) ? record : undefined;
}

export function recordService(instance: string, state: State) {
  const temp = `${recordFile}.tmp`;
  writeFileSync(temp, JSON.stringify({ pid: process.pid, instance, state }), { mode: 0o600 });
  renameSync(temp, recordFile);
}

export function removeServiceRecord() {
  rmSync(recordFile, { force: true });
}
