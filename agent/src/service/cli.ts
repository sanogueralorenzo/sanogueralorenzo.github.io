import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { closeSync, mkdirSync, openSync } from "node:fs";
import { setTimeout as delay } from "node:timers/promises";
import { address, currentService, dataDir, isAgentProcess, logFile, serverEntry } from "./process.ts";

const waitMs = 15_000;

function launch() {
  mkdirSync(dataDir, { recursive: true, mode: 0o700 });
  const log = openSync(logFile, "a", 0o600);
  try {
    const instance = randomBytes(16).toString("hex");
    const child = spawn(process.execPath, ["--experimental-strip-types", serverEntry, instance], {
      detached: true,
      stdio: ["ignore", log, log],
    });
    child.unref();
    return child;
  } finally {
    closeSync(log);
  }
}

async function start() {
  const current = currentService();
  if (current?.state === "running") {
    console.log(`Agent is already running at ${address}`);
    return;
  }
  const child = current ? undefined : launch();
  let launchError: Error | undefined;
  child?.on("error", (error) => { launchError = error; });
  const deadline = Date.now() + waitMs;
  while (Date.now() < deadline) {
    const service = currentService();
    if (service?.state === "running") {
      console.log(`Agent started at ${address}`);
      return;
    }
    if (service?.state === "stopping") throw new Error("Agent is stopping. Run npm start after it stops.");
    if (launchError) throw launchError;
    if (!service && child && (child.exitCode !== null || child.signalCode !== null)) {
      throw new Error(`Agent could not start. Check ${logFile}`);
    }
    await delay(100);
  }
  throw new Error(`Agent did not become ready. Run npm run status and check ${logFile}`);
}

async function stop() {
  const service = currentService();
  if (service) {
    try {
      process.kill(service.pid, "SIGTERM");
    } catch (error) {
      if ((error as NodeJS.ErrnoException).code !== "ESRCH") throw error;
    }
    const deadline = Date.now() + waitMs;
    while (isAgentProcess(service)) {
      if (Date.now() >= deadline) throw new Error(`Agent is still stopping. Check ${logFile}`);
      await delay(100);
    }
  }
  console.log("Agent is stopped.");
}

function status() {
  const service = currentService();
  if (service) {
    const location = service.state === "running" ? ` at ${address}` : "";
    console.log(`Agent is ${service.state}${location} (PID ${service.pid}).`);
  } else {
    console.log("Agent is stopped.");
    process.exitCode = 1;
  }
}

try {
  switch (process.argv[2]) {
    case "start": await start(); break;
    case "stop": await stop(); break;
    case "status": status(); break;
    default: throw new Error("Use npm start, npm stop, or npm run status.");
  }
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  process.exitCode = 1;
}
