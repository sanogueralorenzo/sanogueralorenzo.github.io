#!/usr/bin/env node
import { spawn, spawnSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { once } from "node:events";
import { closeSync, existsSync, mkdtempSync, rmSync, mkdirSync, openSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { homedir, tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath } from "node:url";

const dataDir = join(homedir(), ".agent");
const pidFile = join(dataDir, "service.pid");
const logFile = join(dataDir, "service.log");
const host = "127.0.0.1";
const port = Number(process.env.AGENT_PORT || 4188);
const address = `http://${host}:${port}`;
const integrations = join(import.meta.dirname, "../integrations/cli.py");
const installed = join(process.env.AGENT_BRIDGE_HOME || join(homedir(), ".local/share/agent-bridge"), "config.json");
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
    const response = await fetch(address + "/health", { signal: AbortSignal.timeout(500), redirect: "error" });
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
      env: { ...process.env, AGENT_TAILSCALE: instance === "--tailscale" ? "1" : "" }, detached: true, stdio: ["ignore", log, log],
    });
    await once(child, "spawn");
    child.unref();
    return child;
  } finally {
    closeSync(log);
  }
}

async function start(service?: Service) {
  const child = service ? undefined : await launch();
  const started = await waitFor(async () => {
    if (running()) return ready();
    if (child && (child.exitCode !== null || child.signalCode !== null)) throw new Error(`Agent could not start. Check ${logFile}`);
    return false;
  });
  if (!started) throw new Error(`Agent did not become ready. Check ${logFile}`);
}

if (command === serveFlag) {
  if (!instancePattern.test(instance)) throw new Error("Start Agent with agent start.");
  const { serve } = await import("./server.ts");
  await serve(false, () => {
    writeFileSync(`${pidFile}.tmp`, `${process.pid} ${instance}\n`, { mode: 0o600 });
    renameSync(`${pidFile}.tmp`, pidFile);
  });
  process.exit(0);
}

try {
  const service = running();
  if (command === "mock") {
    const home = mkdtempSync(join(tmpdir(), "agent-"));
    try {
      process.env.HOME = home;
      process.env.AGENT_PORT ||= "4190";
      console.log("Mock workspace " + home);
      await (await import("./server.ts")).serve(true, () => {});
    } finally { rmSync(home, { recursive: true, force: true }); }
  } else if (command === "integrations" || command === "voice") {
    const root = join(import.meta.dirname, "..");
    if (instance !== "stop" && instance !== "status" && instance !== "setup" && !service)
      throw new Error("Run agent start first.");
    const args = command === "integrations"
      ? ["python3", integrations, ...process.argv.slice(3)]
      : instance === "setup" ? [join(root, "voice/install.sh")]
      : [join(root, "voice", process.platform === "darwin" ? "macos" : "linux", "agent-voice"), ...process.argv.slice(3)];
    const result = spawnSync(args[0], args.slice(1), { stdio: "inherit" });
    if (result.error) throw result.error;
    process.exitCode = result.status ?? 1;
  } else if (command === "pair") {
    const { call } = await import("./local.ts");
    const result = await call({ action: instance === "revoke" ? "revoke" : "invite", tailscale: instance === "--tailscale" });
    console.log(result.link || "Devices disconnected.");
  } else if (command === "terminal" || (!command && process.stdin.isTTY)) {
    if (process.stdin.isTTY && process.stdout.isTTY && !service) {
      const { socket } = await import("./local.ts");
      if (!existsSync(socket)) await start();
    }
    await import("../terminal/index.ts");
  } else if (command === "start") {
    await start(service);
    console.log(`Agent is running at ${address}`);
    if (instance === "--tailscale" && service) console.log("Restart Agent to change its Tailscale setting.");
  } else if (command === "stop") {
    if (existsSync(installed)) {
      const stop = spawnSync("python3", [integrations, "stop"], { stdio: "inherit" });
      if (stop.status !== 0) throw new Error("Could not stop integrations.");
    }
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
    console.log("Usage: agent start [--tailscale] | stop | status | pair [--tailscale|revoke] | terminal | mock | integrations setup|start|stop|status | voice [setup|stop]");
    if (command !== "--help") process.exitCode = 1;
  }
} catch (error) {
  const offline = command === "pair" && ["ECONNREFUSED", "ENOENT"].includes((error as NodeJS.ErrnoException).code || "");
  console.error(offline ? "Run agent start first." : error instanceof Error ? error.message : error);
  process.exitCode = 1;
}
