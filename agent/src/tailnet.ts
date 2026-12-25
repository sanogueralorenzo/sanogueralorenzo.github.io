import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync } from "node:fs";
import { createServer, type Server } from "node:https";
import type { RequestListener } from "node:http";
import { networkInterfaces } from "node:os";
import { join } from "node:path";
import { X509Certificate } from "node:crypto";
import { dataDir } from "./config.ts";

function address() {
  const result = execFileSync("tailscale", ["status", "--json", "--peers=false"], { timeout: 3000, encoding: "utf8" });
  const status = JSON.parse(result);
  if (status.BackendState !== "Running") return;
  return (status.TailscaleIPs as string[]).find(ip =>
    /^100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.\d{1,3}\.\d{1,3}$/.test(ip));
}

function certificate(ip: string) {
  mkdirSync(dataDir, { recursive: true, mode: 0o700 });
  const key = join(dataDir, ip + ".key"), cert = key + ".crt";
  const issue = (...args: string[]) => execFileSync("openssl", ["req", "-x509", "-newkey", "ec", "-pkeyopt",
    "ec_paramgen_curve:prime256v1", "-nodes", "-days", "365", "-subj", args.includes("-CA") ? "/CN=Agent Host" : "/CN=Agent", ...args], { timeout: 10000, stdio: ["ignore", "pipe", "pipe"] });
  if (!existsSync(cert)) issue("-addext", "basicConstraints=critical,CA:TRUE", "-keyout", key, "-out", cert);
  const authority = new X509Certificate(readFileSync(cert));
  if (Date.parse(authority.validTo) <= Date.now()) throw new Error("Renew the Tailscale certificate and pair again.");
  return { pin: authority.raw.toString("base64url"), leaf: () => issue("-CA", cert, "-CAkey", key,
    "-addext", "subjectAltName=IP:" + ip, "-addext", "basicConstraints=critical,CA:FALSE",
    "-addext", "extendedKeyUsage=serverAuth", "-keyout", "-", "-out", "-") };
}

let active: { ip: string; pin: string } | undefined;

export function deviceLink(code: string) {
  if (!active) throw new Error("Connect to Tailscale and start Agent with --tailscale.");
  return "https://" + active.ip + ":4189/#" + code + "." + active.pin;
}

export function listenTailnet(listener: RequestListener) {
  let current: Server | undefined;
  let previous: string | undefined;
  function close() {
    current?.close();
    current?.closeAllConnections();
    current = undefined;
    previous = undefined;
    active = undefined;
  }
  function connect() {
    const addresses = Object.values(networkInterfaces()).flat();
    if (previous && addresses.some(item => item?.address === previous)) return;
    close();
    if (!addresses.some(item => item?.address.startsWith("100."))) return;
    try {
      const ip = address();
      if (!ip) return;
      const { pin, leaf } = certificate(ip);
      const pem = leaf();
      current = createServer({ key: pem, cert: pem }, listener);
      current.on("error", error => { console.error(error.message); close(); });
      current.listen(4189, ip, () => { active = { ip, pin }; });
      previous = ip;
    } catch (error) { console.error(error); }
  }
  connect();
  const timer = setInterval(connect, 5000);
  return () => { clearInterval(timer); close(); };
}
