export const ADDRESS = "127.0.0.1:19736";
const origin = chrome.runtime.getURL("").replace(/\/$/, "");
const trusted = chrome.storage.local.setAccessLevel({ accessLevel: "TRUSTED_CONTEXTS" });

const REPAIR = "Restart Agent Bridge with agent-bridge stop and agent-bridge start, then open the extension popup.";
let pairing;

export async function readToken() {
  await trusted;
  return (await chrome.storage.local.get("bridgeToken")).bridgeToken;
}

async function exchange(path, body, token) {
  try {
    return await fetch(`http://${ADDRESS}${path}`, {
      method: body === undefined ? "GET" : "POST", credentials: "omit", redirect: "error", cache: "no-store",
      signal: AbortSignal.timeout(8000),
      headers: { "Content-Type": "application/json", "X-Agent-Bridge-Origin": origin,
        ...(token ? { Authorization: `Bearer ${token}` } : {}) },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });
  } catch { throw new Error("Local bridge is not running. Run agent-bridge start."); }
}

async function bootstrapCode() {
  // Bootstrap is an extension-private resource, never available to Slack or other websites.
  try {
    const response = await fetch(chrome.runtime.getURL("bridge-pairing.json"), { cache: "no-store", credentials: "omit", redirect: "error" });
    if (!response.ok) throw new Error();
    const bootstrap = await response.json();
    if (typeof bootstrap?.code !== "string" || !/^[A-Za-z0-9_-]{20,100}$/.test(bootstrap.code)
        || !Number.isFinite(bootstrap.expiresAt) || bootstrap.expiresAt <= Date.now()) throw new Error();
    return bootstrap.code;
  } catch { throw new Error(REPAIR); }
}

async function pair() {
  const response = await exchange("/pair", { code: await bootstrapCode() });
  if (!response.ok) throw new Error(REPAIR);
  const paired = await response.json().catch(() => null);
  if (typeof paired?.token !== "string" || !/^[A-Za-z0-9_-]{40,100}$/.test(paired.token)) throw new Error(REPAIR);
  await chrome.storage.local.set({ bridgeToken: paired.token });
  return paired.token;
}

export async function request(path, body) {
  const bridgeToken = await readToken();
  if (bridgeToken) {
    const response = await exchange(path, body, bridgeToken);
    if (response.status !== 403) return read(response);
  }
  const latest = await readToken();
  if (latest && latest !== bridgeToken) {
    const response = await exchange(path, body, latest);
    if (response.status !== 403) return read(response);
  }
  // One redemption serves concurrent settings, popup and job requests.
  pairing ??= pair().finally(() => { pairing = undefined; });
  return read(await exchange(path, body, await pairing));
}

async function read(response) {
  if (response.status === 403) throw new Error(REPAIR);
  if (!response.ok) throw Object.assign(new Error("Local bridge rejected the request. Run agent-bridge status on your computer."), { status: response.status });
  try { return await response.json(); } catch { throw new Error("Local bridge returned an invalid response. Run agent-bridge status."); }
}
