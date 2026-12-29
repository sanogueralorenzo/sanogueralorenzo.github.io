import { ADDRESS, readToken, request } from "../../bridge.mjs";

const clients = new Set();
const waiters = new Map();
const validId = id => typeof id === "string" && /^[a-f0-9]{64}$/.test(id);
const timestamp = ts => typeof ts === "string" && /^\d{1,15}\.\d{1,6}$/.test(ts);
const keyword = key => typeof key === "string" && /^[!-~]{1,40}$/.test(key);

function submission(value) {
  const event = value?.event;
  return validId(value?.id) && Array.isArray(value.jobs) && value.jobs.length >= 1 && value.jobs.length <= 2
    && value.jobs.every(validId) && value.jobs[0] !== value.jobs[1]
    && typeof value.pending === "boolean" && typeof value.stop === "boolean"
    && typeof event?.channel === "string" && /^[CDG][A-Z0-9]{1,30}$/.test(event.channel)
    && timestamp(event.ts) && timestamp(event.thread_ts);
}
function validResponse(action, value) {
  switch (action) {
    case "run": return value === null || submission(value);
    case "recover": return Array.isArray(value?.requests) && value.requests.every(submission);
    case "history": return value === null || value?.after === null || timestamp(value?.after);
    case "claim": return typeof value?.claimed === "boolean" && (value.cancelled === undefined || typeof value.cancelled === "boolean");
    case "delivered":
    case "cleaned": return typeof value?.ok === "boolean";
    default: return false;
  }
}
function snapshot(job, value) {
  if (value?.job !== job) throw new Error("Invalid Slack job.");
  switch (value.status) {
    case "queued":
    case "running": return;
    case "ready":
      if (typeof value.answer === "string" && value.answer.trim() && value.answer.length <= 12000) return { job, answer: value.answer };
      break;
    case "failed":
      if (keyword(value.keyword) && typeof value.error?.message === "string" && value.error.message) {
        return { job, keyword: value.keyword, error: value.error };
      }
      break;
    case "cancelled": return { cancelled: true };
    case "sending":
    case "delivered": return { skip: true };
  }
  throw new Error("Invalid Slack job status.");
}

const connecting = { keywords: [], projects: [], error: "Connecting to the local bridge…" };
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
  config = { keywords: [], projects: [], error: "Slack is not configured." };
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
function finish(entry, value, error) {
  const { client, id } = entry;
  if (client.requests.get(id) !== entry) return;
  cancel(client, id);
  post(client, { type: "response", id, ok: !error, ...(error ? { error } : { value }) });
}
async function update(job) {
  const waiting = waiters.get(job);
  if (!waiting) return;
  const connection = config;
  try {
    const answer = snapshot(job, await request(`/slack/jobs/${job}`));
    if (!answer || config !== connection) return;
    for (const entry of waiting) finish(entry, answer);
  } catch (error) {
    if (config.error || config !== connection) return;
    for (const entry of waiting) {
      if (error.status === 404) finish(entry, { cancelled: true });
      else finish(entry, undefined, error.message);
    }
  }
}
function configure(keywords, projects) {
  if (!Array.isArray(keywords) || !keywords.every(keyword)
    || !Array.isArray(projects) || !projects.every(key => typeof key === "string" && /^[a-z][a-z0-9_-]*$/.test(key))) {
    throw new Error("Invalid Slack settings");
  }
  config = { keywords, projects };
  publish();
  for (const id of waiters.keys()) void update(id);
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
    try {
      const enabled = await slackEnabled();
      if (stopped) return;
      if (!enabled) return disableSlack();
      const token = await readToken();
      if (stopped) return;
      socket = new WebSocket(`ws://${ADDRESS}/slack/events`);
      listen(socket, token);
    } catch (error) {
      reconnect(error.message);
    }
  }

  function listen(stream, token) {
    let lastMessage = Date.now();
    handshake = setTimeout(() => stream.close(), 8000);
    stream.onopen = () => { if (!stopped) stream.send(JSON.stringify({ type: "authenticate", token })); };
    stream.onmessage = event => {
      if (stopped) return;
      lastMessage = Date.now();
      try {
        const { type, keywords, projects, job } = JSON.parse(event.data);
        if (type === "job" && validId(job)) void update(job);
        if (type !== "settings") return;
        configure(keywords, projects);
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
  const entry = client.requests.get(id);
  client.requests.delete(id);
  const waiting = waiters.get(entry?.job);
  if (waiting?.delete(entry) && !waiting.size) waiters.delete(entry.job);
}
async function dispatch(client, message) {
  if (message?.type === "ready") { post(client, { type: "settings", settings: config }); return; }
  if (message?.type === "status") {
    client.status = { connected: message.status?.connected === true, error: typeof message.status?.error === "string" ? message.status.error.slice(0, 500) : undefined };
    return;
  }
  if (typeof message?.id !== "string" || message.id.length > 100) return;
  if (message.type === "cancel") { cancel(client, message.id); return; }
  if (message.type !== "request" || client.requests.has(message.id)) return;
  if (client.requests.size >= 128) {
    post(client, { type: "response", id: message.id, ok: false, error: "Too many pending Slack requests." });
    return;
  }
  const entry = { client, id: message.id, job: null };
  client.requests.set(message.id, entry);
  try {
    const { action, payload } = message;
    if (!["run", "wait", "recover", "history", "claim", "delivered", "cleaned"].includes(action)
      || ["wait", "claim", "delivered"].includes(action) && !validId(payload?.job)
      || action === "cleaned" && !validId(payload?.submission)) throw new Error("Invalid Slack operation");
    if (action === "wait") {
      entry.job = payload.job;
      const waiting = waiters.get(entry.job);
      if (waiting) waiting.add(entry);
      else {
        waiters.set(entry.job, new Set([entry]));
        void update(entry.job);
      }
      return;
    }
    const value = await request(`/slack/${action}`, payload);
    if (!validResponse(action, value)) throw new Error("Invalid Slack response.");
    finish(entry, value);
  } catch (error) { finish(entry, undefined, error.message || "Bridge request failed."); }
}
function fromSlack(sender) {
  try { return new URL(sender.url).origin === "https://app.slack.com"; }
  catch { return false; }
}

export function connectPort(port) {
  const sender = port.sender || {};
  if (port.name !== "slack" || !sender.tab || sender.frameId !== 0 || !fromSlack(sender)) {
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
