import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, renameSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";

process.umask(0o077);
const home = homedir();
const directory = join(home, ".agent");
const remote = join(home, ".agent-remote");
const bin = join(home, ".local/bin");
mkdirSync(directory, { recursive: true, mode: 0o700 });

if (existsSync(remote)) {
  const backup = join(directory, "remote-backup-" + Date.now());
  for (const name of readdirSync(remote)) {
    if (!["config.json", "client", "devices", "unsent-draft.txt", "shared", "workspace"].includes(name) && !/^100[.][\d.]+[.]key([.]crt)?$/.test(name)) continue;
    const path = join(directory, name);
    if (existsSync(path)) continue;
    if (name === "config.json") {
      const settings = readFileSync(join(remote, name), "utf8").replaceAll(remote + "/", directory + "/")
        .replaceAll("~/.agent-remote/", "~/.agent/");
      JSON.parse(settings);
      writeFileSync(path, settings);
    } else cpSync(join(remote, name), path, { recursive: true });
  }
  renameSync(remote, backup);
  console.log("Previous device data saved in " + backup);
}

const terminal = join(directory, "terminal-bb0b1de83e7e1ce7.json");
const draft = join(directory, "draft.txt");
if (existsSync(terminal) && !existsSync(draft)) {
  const { drafts, view } = JSON.parse(readFileSync(terminal, "utf8"));
  const text = drafts?.[view]?.text || drafts?.home?.text;
  if (text) writeFileSync(draft, text);
}

for (const name of ["agent-bridge", "agent-voice"]) {
  const path = join(bin, name);
  const backup = join(directory, name + ".previous");
  if (existsSync(path) && !existsSync(backup) && /AGENT_BRIDGE_HOME|Agent Voice.app|agent-voice.service/.test(readFileSync(path, "utf8"))) {
    renameSync(path, backup);
  }
}
