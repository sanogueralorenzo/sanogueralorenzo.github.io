export const ADDRESS = "127.0.0.1:19736";
const origin = chrome.runtime.getURL("").replace(/\/$/, "");
const webKit = /^(safari-web-extension|webkit-extension):\/\//.test(origin);
const trusted = webKit ? undefined : chrome.storage.local.setAccessLevel({ accessLevel: "TRUSTED_CONTEXTS" });

const REPAIR = "Restart Agent Bridge with agent-bridge stop and agent-bridge start, then " +
  (webKit ? "reopen this popup." : "reload the extension.");
let pairing;

export async function readToken() {
  if (webKit) return localStorage.getItem("bridgeToken");
  await trusted;
  return (await chrome.storage.local.get("bridgeToken")).bridgeToken;
}

async function exchange(path, body, token) {
  let response;
  try { response = await fetch(`http://${ADDRESS}${path}`, {
    method: body === undefined ? "GET" : "POST", credentials: "omit", redirect: "error", cache: "no-store",
    signal: AbortSignal.timeout(8000),
    headers: { "Content-Type": "application/json", "X-Agent-Bridge-Origin": origin,
      ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  }); } catch { throw new Error("Local bridge is not running. Run agent-bridge start."); }
  return response;
}

async function pair() {
  // Bootstrap is an extension-private resource, never available to Slack or other websites.
  let bootstrap;
  try {
    if (webKit) {
      bootstrap = await browser.runtime.sendNativeMessage(browser.runtime.id, { type: "pair" });
    } else {
      const response = await fetch(chrome.runtime.getURL("bridge-pairing.json"), { cache: "no-store", credentials: "omit", redirect: "error" });
      if (!response.ok) throw new Error();
      bootstrap = await response.json();
    }
  } catch { throw new Error(REPAIR); }
  if (typeof bootstrap?.code !== "string" || !/^[A-Za-z0-9_-]{20,100}$/.test(bootstrap.code)
      || !Number.isFinite(bootstrap.expiresAt) || bootstrap.expiresAt <= Date.now()) throw new Error(REPAIR);
  const response = await exchange("/pair", { code: bootstrap.code });
  if (!response.ok) throw new Error(REPAIR);
  let paired;
  try { paired = await response.json(); } catch { throw new Error(REPAIR); }
  if (typeof paired?.token !== "string" || !/^[A-Za-z0-9_-]{40,100}$/.test(paired.token)) throw new Error(REPAIR);
  if (webKit) localStorage.setItem("bridgeToken", paired.token);
  else await chrome.storage.local.set({ bridgeToken: paired.token });
  return paired.token;
}

export async function request(path, body) {
  const bridgeToken = await readToken();
  let response = bridgeToken ? await exchange(path, body, bridgeToken) : undefined;
  if (!response || response.status === 403) {
    const latest = await readToken();
    if (latest && latest !== bridgeToken) {
      response = await exchange(path, body, latest);
      if (response.status !== 403) return read(response);
    }
    // One redemption serves concurrent settings, popup and job requests.
    if (!pairing) pairing = pair().finally(() => { pairing = undefined; });
    const token = await pairing;
    response = await exchange(path, body, token);
  }
  return read(response);
}

async function read(response) {
  if (response.status === 403) throw new Error(REPAIR);
  if (!response.ok) throw Object.assign(new Error("Local bridge rejected the request. Run agent-bridge status on your computer."), { status: response.status });
  try { return await response.json(); } catch { throw new Error("Local bridge returned an invalid response. Run agent-bridge status."); }
}
