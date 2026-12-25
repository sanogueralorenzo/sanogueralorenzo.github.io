import { ADDRESS, readToken, request } from "../../bridge.mjs";

const clients = new Set();
const connecting = { keywords: [], error: "Connecting to the local bridge…" };
let config = connecting;
let disconnect;

function post(client, message) {
  try { client.port.postMessage(message); } catch { /* onDisconnect owns cleanup. */ }
}
async function slackEnabled() {
  const { ok } = await request("/slack/status");
  if (typeof ok !== "boolean") throw new Error("Invalid Slack status.");
  return ok;
}
function disableSlack() {
  disconnect?.();
  disconnect = undefined;
  config = { keywords: [], error: "Slack is not configured." };
  publish();
  return { ready: false, detail: config.error };
}
export async function slackStatus() {
  if (!await slackEnabled()) return disableSlack();
  if (clients.size) disconnect ??= connect();
  const pages = [...clients];
  const ready = !config.error && pages.some(client => client.status?.connected);
  const error = pages.length && (config.error || pages.find(client => client.status?.error)?.status.error);
  return { ready, detail: error || (ready ? "Slack connected"
    : pages.length ? "Waiting for Slack to connect." : "Open Slack in this browser.") };
}
function publish() {
  for (const client of clients) post(client, { type: "settings", settings: config });
}
function pendingRequests() {
  return [...clients].flatMap(client => [...client.requests.values()]);
}
function finish(entry, value, error) {
  const { client, id } = entry;
  if (client.requests.get(id) !== entry) return;
  client.requests.delete(id);
  post(client, { type: "response", id, ok: !error, ...(error ? { error } : { value }) });
}
async function update(job) {
  const waiting = pendingRequests().filter(entry => entry.job === job);
  if (!waiting.length) return;
  const connection = config;
  try {
    const value = await request(`/slack/jobs/${job}`);
    if (["queued", "running"].includes(value.status)) return;
    const answer = value.status === "ready" ? { job, answer: value.answer }
      : value.status === "failed" && value.error ? { job, keyword: value.keyword, error: value.error }
      : value.status === "cancelled" ? { cancelled: true } : { skip: true };
    for (const entry of waiting) finish(entry, answer);
  } catch (error) {
    // A reconnect takes a fresh snapshot; never replay the original run request.
    if (config.error || config !== connection) return;
    for (const entry of waiting) {
      if (error.status === 404) finish(entry, { cancelled: true });
      else finish(entry, undefined, error.message);
    }
  }
}
function configure(keywords) {
  if (!Array.isArray(keywords) || !keywords.every(k => typeof k === "string" && /^[!-~]{1,40}$/.test(k))) {
    throw new Error("Invalid Slack settings");
  }
  config = { keywords };
  publish();
  for (const id of new Set(pendingRequests().map(entry => entry.job).filter(Boolean))) void update(id);
}
function connect() {
  config = connecting;
  let stopped = false, socket, retry, handshake, heartbeat, attempts = 0;

  function reconnect(error) {
    if (stopped) return;
    config = { ...config, error };
    publish();
    retry = setTimeout(open, Math.min(30000, 1000 * 2 ** attempts++));
  }

  async function open() {
    let token;
    try {
      const enabled = await slackEnabled();
      if (stopped) return;
      if (!enabled) return disableSlack();
      token = await readToken();
      if (stopped) return;
      socket = new WebSocket(`ws://${ADDRESS}/slack/events`);
    } catch (error) {
      reconnect(error.message);
      return;
    }
    const stream = socket;
    let lastMessage = Date.now();
    handshake = setTimeout(() => stream.close(), 8000);
    stream.onopen = () => { if (!stopped) stream.send(JSON.stringify({ type: "authenticate", token })); };
    stream.onmessage = event => {
      if (stopped) return;
      lastMessage = Date.now();
      try {
        const { type, keywords, job } = JSON.parse(event.data);
        if (type === "job" && /^[a-f0-9]{64}$/.test(job)) void update(job);
        if (type !== "settings") return;
        configure(keywords);
        clearTimeout(handshake);
        clearInterval(heartbeat);
        attempts = 0;
        heartbeat = setInterval(() => {
          if (Date.now() - lastMessage > 40000) stream.close();
          else if (stream.readyState === WebSocket.OPEN) stream.send(JSON.stringify({ type: "ping" }));
        }, 20000);
      } catch { stream.close(); }
    };
    stream.onerror = () => stream.close();
    stream.onclose = () => {
      clearTimeout(handshake);
      clearInterval(heartbeat);
      reconnect("Local bridge disconnected. Reconnecting automatically…");
    };
  }

  void open();
  return () => {
    stopped = true;
    clearTimeout(retry);
    clearTimeout(handshake);
    clearInterval(heartbeat);
    socket?.close();
  };
}
function cancel(client, id) {
  client.requests.delete(id);
}
async function dispatch(client, message) {
  if (message?.type === "ready") { post(client, { type: "settings", settings: config }); return; }
  if (message?.type === "status") {
    client.status = { connected: message.status?.connected === true, error: typeof message.status?.error === "string" ? message.status.error.slice(0, 500) : undefined };
    return;
  }
  if (typeof message?.id !== "string" || message.id.length > 100) return;
  if (message.type === "cancel") { cancel(client, message.id); return; }
  if (message.type !== "request" || client.requests.has(message.id) || client.requests.size >= 128) return;
  const entry = { client, id: message.id, job: null };
  client.requests.set(message.id, entry);
  try {
    const { action, payload } = message;
    const id = /^[a-f0-9]{64}$/;
    if (!["run", "wait", "recover", "history", "claim", "delivered", "cleaned"].includes(action)
      || ["wait", "claim", "delivered"].includes(action) && !id.test(payload?.job)
      || action === "cleaned" && !id.test(payload?.submission)) throw new Error("Invalid Slack operation");
    if (action === "wait") { entry.job = payload.job; void update(entry.job); return; }
    const value = await request(`/slack/${action}`, payload);
    if (action === "run" && !(Array.isArray(value.jobs) && value.jobs.length >= 1 && value.jobs.length <= 2
      && id.test(value.id) && value.jobs.every(job => id.test(job)) && value.jobs[0] !== value.jobs[1]
      && typeof value.pending === "boolean" && typeof value.stop === "boolean" && value.event)) {
      throw new Error("Invalid Slack submission");
    }
    finish(entry, value);
  } catch (error) { finish(entry, undefined, error.message || "Bridge request failed."); }
}
export function connectPort(port) {
  const sender = port.sender || {};
  let url; try { url = new URL(sender.url); } catch { port.disconnect(); return; }
  if (port.name !== "slack" || !sender.tab || sender.frameId !== 0 || url.origin !== "https://app.slack.com") {
    port.disconnect();
    return;
  }
  const client = { port, requests: new Map(), status: null };
  clients.add(client);
  port.onMessage.addListener(message => { void dispatch(client, message); });
  port.onDisconnect.addListener(() => {
    for (const id of client.requests.keys()) cancel(client, id);
    clients.delete(client);
    if (!clients.size) {
      disconnect?.();
      disconnect = undefined;
      config = connecting;
    }
  });
  post(client, { type: "settings", settings: config });
  disconnect ??= connect();
}
