import { runTerminal } from "./app.ts";

if (!process.stdin.isTTY || !process.stdout.isTTY) {
  console.error("Agent needs an interactive terminal.");
  process.exitCode = 1;
} else {
  runTerminal();
}
