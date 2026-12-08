#!/usr/bin/env node
import { spawn, spawnSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { once } from "node:events";
import { closeSync, mkdirSync, openSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath } from "node:url";

const dataDir = join(homedir(), ".agent");
const pidFile = join(dataDir, "service.pid");
const logFile = join(dataDir, "service.log");
const host = "127.0.0.1";
const port = 4180;
const address = `http://${host}:${port}`;
const serveFlag = "--serve-agent";
const instancePattern = /^[a-f0-9]{32}$/;
const [command, instance] = process.argv.slice(2);
type Service = { pid: number; instance: string };

function alive({ pid, instance }: Service) {
  const result = spawnSync("ps", ["-ww", "-p", String(pid), "-o", "args="], { encoding: "utf8" });
  if (result.error) throw result.error;
  return result.status === 0 && result.stdout.trimEnd().endsWith(` ${serveFlag} ${instance}`);
}

function running() {
  let record: string;
  try {
    record = readFileSync(pidFile, "utf8");
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === "ENOENT") return;
    throw error;
  }
  const [pid, instance] = record.trim().split(" ");
  const service = { pid: Number(pid), instance };
  if (Number.isSafeInteger(service.pid) && service.pid > 1 && instancePattern.test(instance) && alive(service)) return service;
}

async function ready() {
  try {
    const response = await fetch(address, { signal: AbortSignal.timeout(500), redirect: "error" });
    await response.body?.cancel();
    return response.ok;
  } catch {
    return false;
  }
}

async function waitFor(check: () => boolean | Promise<boolean>) {
  const deadline = Date.now() + 15_000;
  while (Date.now() < deadline) {
    if (await check()) return true;
    await delay(100);
  }
  return false;
}

async function launch() {
  mkdirSync(dataDir, { recursive: true, mode: 0o700 });
  const log = openSync(logFile, "a", 0o600);
  try {
    const entry = fileURLToPath(import.meta.url);
    const child = spawn(process.execPath, [entry, serveFlag, randomBytes(16).toString("hex")], {
      detached: true, stdio: ["ignore", log, log],
    });
    await once(child, "spawn");
    child.unref();
    return child;
  } finally {
    closeSync(log);
  }
}

if (command === serveFlag) {
  if (!instancePattern.test(instance)) throw new Error("Start Agent with agent start.");
  const { serve } = await import("./server.ts");
  await serve(dataDir, host, port, () => {
    writeFileSync(`${pidFile}.tmp`, `${process.pid} ${instance}\n`, { mode: 0o600 });
    renameSync(`${pidFile}.tmp`, pidFile);
  });
  process.exit(0);
}

try {
  const service = running();
  if (command === "start") {
    const child = service ? undefined : await launch();
    const started = await waitFor(async () => {
      if (running()) return ready();
      if (child && (child.exitCode !== null || child.signalCode !== null)) throw new Error(`Agent could not start. Check ${logFile}`);
      return false;
    });
    if (!started) throw new Error(`Agent did not become ready. Check ${logFile}`);
    console.log(`Agent is running at ${address}`);
  } else if (command === "stop") {
    if (service) {
      try {
        process.kill(service.pid, "SIGTERM");
      } catch (error) {
        if ((error as NodeJS.ErrnoException).code !== "ESRCH") throw error;
      }
      if (!await waitFor(() => !alive(service))) throw new Error(`Agent is still stopping. Check ${logFile}`);
    }
    console.log("Agent is stopped.");
  } else if (command === "status") {
    if (service) {
      const detail = await ready() ? `running at ${address}` : "active, with the web UI unavailable";
      console.log(`Agent is ${detail} (PID ${service.pid}).`);
    } else {
      console.log("Agent is stopped.");
      process.exitCode = 1;
    }
  } else {
    console.log("Usage: agent start | stop | status");
    if (command !== "--help") process.exitCode = 1;
  }
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  process.exitCode = 1;
}
