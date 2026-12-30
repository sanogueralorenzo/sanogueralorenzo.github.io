/* Slack owns authentication. Only message context and answers cross the extension boundary. */
(() => {
  "use strict";
  const page = window;
  page.agentBridgeSlack?.dispose?.();
  const state = { running: false, connected: false, received: 0, replies: 0, pending: 0, error: null, standby: false };
  let settings = { keywords: [], projects: [] };
  let session, waiting, retry, disposed = false;
  const pending = new Map();
  const timestamp = ts => typeof ts === "string" && /^\d{1,15}\.\d{1,6}$/.test(ts);
  function compare(a, b) {
    if (a.length === b.length && a.indexOf(".") === b.indexOf(".")) return a === b ? 0 : a < b ? -1 : 1;
    const [seconds, micros] = a.split(".");
    const [other, fraction] = b.split(".");
    return Number(seconds) - Number(other) || Number(micros.padEnd(6, "0")) - Number(fraction.padEnd(6, "0"));
  }

  function emit(type, payload) {
    page.postMessage({ source: "agent-bridge-slack-listener", type, ...payload }, page.location.origin);
  }
  function publishStatus() {
    emit("status", { status: { ...state } });
  }
  function failure(message) { return Object.assign(new Error(message), { publicMessage: message }); }
  function errorMessage(error) { return error?.publicMessage || "Request failed. Run agent-bridge status on your computer."; }
  function remember(set, value) {
    set.add(value);
    if (set.size > 1024) set.delete(set.values().next().value);
  }
  function credential() {
    const team = page.location.pathname.match(/^\/client\/([A-Z0-9]+)(?:\/|$)/)?.[1];
    try {
      const config = JSON.parse(page.localStorage.getItem("localConfig_v2") || "{}");
      const token = config?.teams?.[team]?.token;
      return team && typeof token === "string" && token.startsWith("xoxc-") ? { team, token } : null;
    } catch { return null; }
  }
  function sameAccount(s, auth) {
    return auth !== null && auth.team === s.team && auth.token === s.token;
  }
  function current(s) {
    return !disposed && session === s && !s.abort.signal.aborted && sameAccount(s, credential());
  }
  function assertCurrent(s) {
    if (!current(s)) throw failure("Listener stopped or Slack account changed.");
  }
  async function api(s, method, values = {}) {
    assertCurrent(s);
    const response = await page.fetch(`/api/${method}`, {
      method: "POST", credentials: "same-origin", mode: "same-origin", redirect: "error",
      signal: AbortSignal.any([s.abort.signal, AbortSignal.timeout(20000)]),
      body: new URLSearchParams({ ...values, token: s.token }),
    });
    assertCurrent(s);
    if (!response.ok) throw failure(response.status === 429 ? "Slack rate limited. Try later." : `Slack HTTP ${response.status}.`);
    const result = await response.json();
    assertCurrent(s);
    if (result?.ok !== true) {
      const messages = {
        invalid_auth: "Slack sign-in expired. Sign in again in this browser.",
        not_authed: "Sign in to Slack in this browser.", token_revoked: "Slack sign-in expired. Sign in again in this browser.",
        channel_not_found: "Slack could not access this conversation. Check your membership.",
        is_archived: "This Slack conversation is archived. Use an active conversation.",
        ratelimited: "Slack rate limited requests. Retry later.",
      };
      const code = typeof result?.error === "string" && /^[a-z_]+$/.test(result.error) ? result.error : "request_failed";
      const error = failure(Object.hasOwn(messages, code) ? messages[code] : `Slack ${method}: ${code}`);
      throw Object.assign(error, { slackCode: code });
    }
    return result;
  }
  async function bridge(s, action, payload) {
    assertCurrent(s);
    const id = page.crypto.randomUUID();
    return new Promise((resolve, reject) => {
      const cancel = () => { page.clearTimeout(timer); s.abort.signal.removeEventListener("abort", cancel); pending.delete(id); emit("cancel", { id }); reject(failure("Listener stopped.")); };
      s.abort.signal.addEventListener("abort", cancel, { once: true });
      const timer = action === "wait" ? undefined : page.setTimeout(cancel, 20000);
      pending.set(id, {
        resolve(value) { page.clearTimeout(timer); s.abort.signal.removeEventListener("abort", cancel); resolve(value); },
        reject(message) { page.clearTimeout(timer); s.abort.signal.removeEventListener("abort", cancel); reject(failure(typeof message === "string" ? message.slice(0, 500) : "Local bridge request failed. Run agent-bridge status.")); },
      });
      emit("request", { id, action, payload });
    });
  }
  async function eyes(s, event, action) {
    try {
      await api(s, `reactions.${action}`, { channel: event.channel, timestamp: event.ts, name: "eyes" });
      return true;
    } catch (error) {
      return action === "remove" && ["no_reaction", "message_not_found"].includes(error?.slackCode);
    }
  }
  async function history(s, event, after) {
    if (!event.thread_ts || event.thread_ts === event.ts) return [];
    if (after && compare(after, event.ts) >= 0) return [];
    const messages = new Map(), visited = new Set();
    let cursor = "";
    do {
      const result = await api(s, "conversations.replies", {
        channel: event.channel, ts: event.thread_ts, latest: event.ts, inclusive: "true", limit: "200",
        ...(after ? { oldest: after } : {}), ...(cursor ? { cursor } : {}),
      });
      if (!Array.isArray(result.messages)) throw failure("Slack returned invalid thread history.");
      for (const m of result.messages) {
        if (timestamp(m?.ts) && compare(m.ts, event.ts) < 0 && (!after || compare(m.ts, after) > 0)) {
          messages.set(m.ts, { ts: m.ts, user: m.user || m.bot_id || "unknown", text: (m.text || "").slice(0, 12000) });
        }
      }
      cursor = result.response_metadata?.next_cursor || "";
      if (messages.size > 1000 || visited.size >= 1000 || typeof cursor !== "string" || visited.has(cursor) && cursor) throw failure("Thread too large. Start a new thread.");
      visited.add(cursor);
    } while (cursor);
    return [...messages.values()].sort((a, b) => compare(a.ts, b.ts));
  }
  const prefixKey = word => word && /^[!-~]+$/.test(word) ? word.toLowerCase() : null;
  function route(event, s) {
    if (event.subtype && event.subtype !== "thread_broadcast" || event.bot_id || event.app_id
      || !/^[CDG][A-Z0-9]+$/.test(event.channel || "") || !timestamp(event.ts) || event.thread_ts && !timestamp(event.thread_ts)
      || Number(event.ts) < s.started || typeof event.text !== "string" || event.text.length > 12000
      || s.sent.has(event.client_msg_id) || s.seen.has(`${event.channel}:${event.ts}`)) return;
    const keyword = event.text.match(/^([!-~]{1,40})\s+\S/)?.[1].toLowerCase();
    if (!keyword || !settings.keywords.includes(keyword)) return;
    const [, second, third, fourth] = event.text.trimEnd().split(/\s+/, 4);
    const next = prefixKey(second);
    if (next === "stop" && !third) return { keyword, stop: true };
    const paired = settings.keywords.includes(next);
    if (paired && (next === keyword || !third)) return;
    const project = paired ? prefixKey(third) : next;
    if (settings.keywords.includes(project)) return;
    if (settings.projects.includes(project)) {
      if (!(paired ? fourth : third)) return;
    } else if (!event.thread_ts || event.thread_ts === event.ts) return;
    return { keyword, paired };
  }
  async function deliver(s, event, job) {
    const result = await bridge(s, "wait", { job });
    assertCurrent(s);
    if (result.skip || result.cancelled) return true;
    const diagnostic = result.error?.message;
    const answer = diagnostic ? `⚠️ **${result.keyword.replace(/[^\w]/g, "\\$&")}** ${diagnostic}` : result.answer;
    if (typeof answer !== "string" || !answer.trim() || answer.length > 12000) throw failure("Command returned an invalid answer.");
    const claim = await bridge(s, "claim", { job });
    if (claim?.claimed !== true) return claim?.cancelled === true;
    assertCurrent(s);
    const clientId = page.crypto.randomUUID();
    remember(s.sent, clientId);
    try {
      const posted = await api(s, "chat.postMessage", {
        channel: event.channel, thread_ts: event.thread_ts || event.ts, markdown_text: answer,
        client_msg_id: clientId, unfurl_links: "false", unfurl_media: "false",
      });
      if (!timestamp(posted.ts)) throw failure("Slack delivery could not be verified.");
      remember(s.seen, `${event.channel}:${posted.ts}`);
      const receipt = await bridge(s, "delivered", { job, ts: posted.ts });
      if (!receipt.ok) throw failure("Slack delivery could not be recorded.");
    } catch (error) {
      throw Object.assign(error, { sendUncertain: true });
    }
    state.replies++;
    state.error = diagnostic ? `${result.keyword}: ${diagnostic}` : null;
    return true;
  }
  async function deliverSubmission(s, { id, jobs, event }, acknowledged) {
    const results = await Promise.allSettled(jobs.map(job => deliver(s, event, job)));
    if (results.every(result => result.status === "fulfilled" ? result.value : result.reason?.sendUncertain)) {
      await acknowledged;
      if (await eyes(s, event, "remove")) await bridge(s, "cleaned", { submission: id });
    }
    const rejected = results.find(result => result.status === "rejected");
    if (rejected) throw rejected.reason;
  }
  function track(s, event, admit, { stop = false, recovering = false } = {}) {
    state.pending++;
    const key = `${event.channel}:${event.thread_ts || event.ts}`;
    const submit = async () => {
      const receipt = await admit();
      if (!receipt?.pending || s.jobs.has(receipt.id)) return;
      if (!recovering) state.received++;
      const { id } = receipt;
      s.jobs.add(id);
      const acknowledged = recovering ? Promise.resolve() : eyes(s, receipt.event, "add");
      return { receipt, acknowledged };
    };
    // Stops bypass both queues. Other requests are admitted in order without waiting for replies.
    const accepted = stop ? submit() : (s.admissions.get(key) || Promise.resolve()).then(submit);
    if (!stop) {
      const admission = accepted.then(() => {}, () => {});
      s.admissions.set(key, admission);
      void admission.then(() => { if (s.admissions.get(key) === admission) s.admissions.delete(key); });
    }
    const work = (!stop && s.threads.get(key) || Promise.resolve()).then(async () => {
      const submission = await accepted;
      if (!submission) return;
      const { receipt, acknowledged } = submission;
      try { await deliverSubmission(s, receipt, acknowledged); }
      finally { s.jobs.delete(receipt.id); }
    })
      .catch(error => {
        if (!current(s)) return;
        state.error = errorMessage(error);
        if (!recovering && !error?.sendUncertain && !s.recovery) {
          s.recovery = page.setTimeout(() => {
            s.recovery = undefined;
            if (current(s)) void recover(s);
          }, 1000);
        }
      })
      .finally(() => {
        if (session === s) state.pending--;
        if (s.threads.get(key) === work) s.threads.delete(key);
        publishStatus();
      });
    if (!stop) s.threads.set(key, work);
    publishStatus();
  }
  async function recover(s) {
    try {
      const result = await bridge(s, "recover", { team: s.team, user: s.user });
      assertCurrent(s);
      for (const receipt of result.requests) {
        const { id, event, stop } = receipt;
        const key = `${event.channel}:${event.ts}`;
        if (s.jobs.has(id)) continue;
        remember(s.seen, key);
        track(s, event, () => receipt, { stop, recovering: true });
      }
    } catch (error) { if (current(s)) { state.error = errorMessage(error); publishStatus(); } }
  }
  function receive(s, event) {
    const command = route(event, s);
    if (!command || !current(s)) return;
    const { keyword, paired, stop } = command;
    remember(s.seen, `${event.channel}:${event.ts}`);
    if (!stop && state.pending >= 100) { state.error = "Queue full. Send the command again later."; publishStatus(); return; }
    const payload = {
      team: s.team, user: s.user, channel: event.channel, ts: event.ts,
      thread_ts: event.thread_ts || event.ts, text: event.text, messages: [],
    };
    const scope = `${event.channel}:${payload.thread_ts}:${keyword}`;
    if (stop) {
      if (!s.stops.has(scope) || compare(s.stops.get(scope), event.ts) < 0) s.stops.set(scope, event.ts);
      if (s.stops.size > 1024) s.stops.delete(s.stops.keys().next().value);
      track(s, event, () => bridge(s, "run", payload), { stop: true });
      return;
    }
    const stopped = () => !paired && s.stops.has(scope) && compare(event.ts, s.stops.get(scope)) < 0;
    track(s, event, async () => {
      if (stopped()) return;
      const result = payload.thread_ts === event.ts ? { after: null } : await bridge(s, "history", payload);
      if (!result || stopped()) return;
      const { after } = result;
      const messages = await history(s, event, after);
      if (stopped()) return;
      return bridge(s, "run", { ...payload, messages, history_after: after });
    });
  }
  function disconnect(s) {
    page.clearTimeout(s.reconnect); page.clearInterval(s.heartbeat); page.clearTimeout(s.helloTimeout);
    s.socket?.close();
  }
  function parseEvent(data) {
    try { return JSON.parse(data); } catch { return null; }
  }
  async function connect(s, identity) {
    if (!current(s)) return;
    try {
      const auth = identity ?? await api(s, "auth.test");
      if (auth.user_id !== s.user || auth.bot_id) throw failure("Slack account changed.");
      assertCurrent(s);
      const query = new URLSearchParams({ token: s.token, gateway_server: `${s.gateway}-1`, slack_client: "desktop", batch_presence_aware: "1" });
      const socket = s.socket = new page.WebSocket(`wss://wss-primary.slack.com/?${query}`);
      socket.onmessage = ({ data }) => {
        if (session !== s || s.socket !== socket) return;
        const event = parseEvent(data);
        if (event?.type === "hello") {
          page.clearTimeout(s.helloTimeout); s.attempts = 0; state.connected = true; state.error = null; publishStatus();
        } else if (event?.type === "goodbye") socket.close();
        else if (event?.type === "message" && event.user === s.user) receive(s, event);
      };
      socket.onerror = () => { if (current(s)) { state.error = "Slack disconnected; reconnecting"; publishStatus(); socket.close(); } };
      socket.onclose = () => {
        page.clearInterval(s.heartbeat); page.clearTimeout(s.helloTimeout);
        if (current(s)) {
          state.connected = false; publishStatus();
          s.reconnect = page.setTimeout(() => connect(s), Math.min(30000, 1000 * 2 ** Math.min(5, s.attempts++)));
        }
      };
      s.helloTimeout = page.setTimeout(() => socket.close(), 20000);
      s.heartbeat = page.setInterval(() => { if (socket.readyState === 1) socket.send(JSON.stringify({ type: "ping", id: ++s.sequence })); }, 15000);
    } catch (error) {
      if (current(s)) { state.error = errorMessage(error); publishStatus(); s.reconnect = page.setTimeout(() => connect(s), 10000); }
    }
  }
  function end() {
    page.clearTimeout(retry); retry = undefined;
    waiting?.abort.abort(); waiting = null;
    if (session) {
      const old = session; session = null;
      page.clearTimeout(old.recovery);
      old.abort.abort(); disconnect(old); old.release?.();
    }
    state.running = state.connected = state.standby = false; state.pending = 0;
  }
  function attach(auth) {
    if (!page.navigator.locks) { state.error = "This browser needs Web Locks support."; publishStatus(); return; }
    const candidate = waiting = { ...auth, abort: new AbortController() };
    state.standby = true; publishStatus();
    // Queue once. The browser grants ownership immediately when the leader releases it.
    void page.navigator.locks.request(`agent-bridge-slack:${auth.team}`, { signal: candidate.abort.signal }, async () => {
      if (disposed || candidate.abort.signal.aborted || !settings.keywords.length
        || !sameAccount(auth, credential())) return;
      const s = session = { ...auth, abort: candidate.abort, started: Date.now() / 1000,
        seen: new Set(), sent: new Set(), jobs: new Set(), threads: new Map(), admissions: new Map(), stops: new Map(), attempts: 0, sequence: 0 };
      const held = new Promise(resolve => { s.release = resolve; });
      state.running = true; state.standby = false; state.error = null; publishStatus();
      try {
        const identity = await api(s, "auth.test");
        if (identity.bot_id || !identity.user_id) throw failure("A signed-in human Slack account is required.");
        s.user = identity.user_id;
        s.gateway = (await api(s, "team.info")).team.id;
        await recover(s);
        await connect(s, identity);
        await held;
      } catch (error) {
        if (session === s) {
          end(); state.error = errorMessage(error); publishStatus();
          retry = page.setTimeout(() => { retry = undefined; sync(); }, 10000);
        }
      }
    }).catch(error => {
      if (!candidate.abort.signal.aborted && !disposed) { state.error = errorMessage(error); publishStatus(); }
    }).finally(() => { if (waiting === candidate) waiting = null; });
  }
  function sync() {
    if (disposed) return;
    const auth = credential();
    const attached = session || waiting;
    if (attached && !sameAccount(attached, auth)) end();
    if (!settings.keywords.length) { end(); publishStatus(); return; }
    if (!session && !waiting && auth && !retry) attach(auth);
  }
  function configure(value) {
    if (!Array.isArray(value?.keywords) || !value.keywords.every(k => typeof k === "string" && /^[!-~]{1,40}$/.test(k))) throw failure("Invalid hook keywords.");
    if (!Array.isArray(value.projects) || !value.projects.every(key => typeof key === "string" && /^[a-z][a-z0-9_-]*$/.test(key))) throw failure("Invalid Slack projects.");
    const next = { keywords: [...value.keywords], projects: [...value.projects], error: value.error || null };
    const changed = ["keywords", "projects"].some(field => next[field].length !== settings[field].length
      || next[field].some((key, i) => key !== settings[field][i]));
    if (!changed && next.error === settings.error) return;
    const reconnected = settings.error && !next.error;
    if (changed) end();
    settings = next; state.error = next.error;
    if (changed) sync();
    else if (reconnected && session?.user) void recover(session);
    publishStatus();
  }
  function onMessage(event) {
    if (event.source !== page || event.origin !== page.location.origin || event.data?.source !== "agent-bridge-slack-relay") return;
    const data = event.data;
    if (data.type === "configure") { try { configure(data.settings); } catch { state.error = "Invalid hook settings."; publishStatus(); } }
    if (data.type === "response") {
      const entry = pending.get(data.id); if (!entry) return;
      pending.delete(data.id); data.ok === true ? entry.resolve(data.value) : entry.reject(data.error);
    }
  }
  function dispose() {
    disposed = true; end();
    for (const cleanup of watchers) cleanup();
    page.removeEventListener("message", onMessage);
  }
  page.addEventListener("message", onMessage);
  const watchers = [];
  function watch(target, event, callback) {
    target?.addEventListener(event, callback);
    watchers.push(() => target?.removeEventListener(event, callback));
  }
  watch(page, "pagehide", event => {
    if (!event.persisted) return dispose();
    settings = { keywords: [], projects: [] };
    end();
  });
  watch(page, "storage", event => { if (event.key === "localConfig_v2" || event.key === null) sync(); });
  for (const event of ["popstate", "hashchange", "pageshow", "focus", "online"]) watch(page, event, sync);
  watch(page.navigation, "currententrychange", sync);
  // Storage events only fire in other documents. Notify after same-page Slack auth writes too.
  const storage = page.Storage?.prototype;
  for (const name of ["setItem", "removeItem", "clear"]) {
    const original = storage?.[name];
    if (!original) continue;
    const wrapped = function (...args) {
      const result = Reflect.apply(original, this, args);
      if (this === page.localStorage && (name === "clear" || String(args[0]) === "localConfig_v2")) sync();
      return result;
    };
    storage[name] = wrapped;
    watchers.push(() => { if (storage[name] === wrapped) storage[name] = original; });
  }
  page.agentBridgeSlack = Object.freeze({ configure, dispose,
    status: () => Object.freeze({ ...state, keywords: [...settings.keywords] }) });
  publishStatus(); emit("ready", {});
})();
