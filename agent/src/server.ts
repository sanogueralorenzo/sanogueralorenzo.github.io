import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { Agent } from "./agent.ts";
import { dataDir, validInstance } from "./service/process.ts";
import { serveAgent } from "./service/serve.ts";

const instance = process.argv[2];
if (!validInstance(instance)) throw new Error("Start Agent with npm start.");
const workspace = resolve(fileURLToPath(new URL("../..", import.meta.url)));
await serveAgent(instance, () => Agent.open(dataDir, workspace));
process.exit(0);
