import { createHash, randomBytes, randomUUID } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { dataDir } from "./config.ts";

const devices = join(dataDir, "devices");
const invitation = join(dataDir, "invitation");
export const digest = (text: string) => createHash("sha256").update(text).digest("hex");

function save(path: string, value: object) {
  mkdirSync(dataDir, { recursive: true, mode: 0o700 });
  const temporary = path + "." + randomUUID();
  writeFileSync(temporary, JSON.stringify(value), { mode: 0o600 });
  renameSync(temporary, path);
}

function known(): Record<string, number> {
  return existsSync(devices) ? JSON.parse(readFileSync(devices, "utf8")) : {};
}

export function invite() {
  const code = randomBytes(12).toString("base64url");
  save(invitation, { hash: digest(code), expires: Date.now() + 300000 });
  return code;
}

export function pair(code: string) {
  if (!existsSync(invitation)) throw new Error("Request a fresh pairing link.");
  const { hash, expires } = JSON.parse(readFileSync(invitation, "utf8"));
  if (hash !== digest(code) || expires < Date.now()) throw new Error("Invalid or expired pairing link.");
  rmSync(invitation);
  const token = randomBytes(32).toString("base64url");
  save(devices, { ...known(), [digest(token)]: Date.now() });
  return token;
}

export function allowed(token: string) {
  return !!token && Object.hasOwn(known(), digest(token));
}

export function revoke(token?: string) {
  const remaining = known();
  if (token) delete remaining[digest(token)];
  else rmSync(invitation, { force: true });
  save(devices, token ? remaining : {});
}
