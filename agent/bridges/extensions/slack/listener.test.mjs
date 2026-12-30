import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const source = readFileSync(new URL("./listener.js", import.meta.url), "utf8");
const settle = async () => { for (let i = 0; i < 10; i++) await new Promise(resolve => setImmediate(resolve)); };
function locks() {
  const queues = new Map();
  return { request(key, options, fn) {
    return new Promise((resolve, reject) => {
      if (!queues.has(key)) queues.set(key, []);
      const queue = queues.get(key);
      const entry = { start() {
        entry.started = true;
        options.signal.removeEventListener('abort', abort);
        Promise.resolve().then(() => fn({ name: key })).then(resolve, reject).finally(() => {
          queue.shift(); if (queue.length) queue[0].start(); else queues.delete(key);
        });
      } };
      const abort = () => { if (!entry.started) { queue.splice(queue.indexOf(entry), 1); reject(new Error('Aborted')); } };
      options.signal.addEventListener('abort', abort, { once: true });
      queue.push(entry); if (queue.length === 1) entry.start();
    });
  } };
}

function fixture({ manager = locks(), action, failPost = false, recovery = [], threadPage, beforeReaction } = {}) {
  const calls = [], sockets = [], timers = new Map(), timeouts = new Map(), messages = [], listeners = new Map();
  let serial = 0, token = 'fixture';
  const intervals = new Set();
  const claimed = new Set();
  class Socket {
    readyState = 1;
    constructor(url) { this.url = url; sockets.push(this); }
    event(value) { this.onmessage?.({ data: JSON.stringify(value) }); }
    send() {}
    close() { this.readyState = 3; this.onclose?.(); }
  }
  const page = {
    location: { origin: 'https://app.slack.com', pathname: '/client/ETEST/CGENERAL' },
    navigator: { locks: manager },
    localStorage: { getItem: () => JSON.stringify({ teams: { ETEST: { token: ['xoxc', token].join('-') } } }) },
    crypto: { randomUUID: () => `fixture-${++serial}` },
    WebSocket: Socket,
    async fetch(url, options) {
      const method = url.split('/').at(-1), values = Object.fromEntries(options.body);
      calls.push({ method, values, options });
      if (method === 'reactions.add') await beforeReaction?.(values);
      if (method === 'chat.postMessage' && failPost) throw new Error('Unknown network delivery');
      let result = {};
      if (method === 'auth.test') result = { user_id: 'UTEST' };
      if (method === 'team.info') result = { team: { id: 'ETEST' } };
      if (method === 'conversations.replies') result = threadPage ? await threadPage(values) : { messages: [message({ ts: '2000000001.000001', text: 'Earlier context' })] };
      if (method === 'chat.postMessage') {
        result = { ts: `2000000099.${String(++serial).padStart(6, '0')}` };
        sockets.at(-1).event(message({ ts: result.ts, text: values.markdown_text, channel: values.channel, client_msg_id: values.client_msg_id }));
      }
      return { ok: true, json: async () => ({ ok: true, ...result }) };
    },
    setTimeout: (fn, ms) => { const id = ++serial; timers.set(id, fn); timeouts.set(id, ms); return id; },
    clearTimeout: id => { timers.delete(id); timeouts.delete(id); },
    setInterval: fn => { const id = ++serial; timers.set(id, fn); intervals.add(id); return id; },
    clearInterval: id => { timers.delete(id); intervals.delete(id); },
    addEventListener(name, fn) { if (!listeners.has(name)) listeners.set(name, new Set()); listeners.get(name).add(fn); },
    removeEventListener(name, fn) { listeners.get(name)?.delete(fn); },
    postMessage(data) {
      messages.push(data);
      if (data.type === 'request') {
        const fallback = data.action === 'run' ? receipt(`job-${data.id}`, data.payload)
          : data.action === 'wait' ? { job: data.payload.job, answer: 'Test agent answer' }
          : data.action === 'recover' ? { requests: typeof recovery === 'function' ? recovery() : recovery }
          : data.action === 'history' ? { after: null }
          : data.action === 'claim' ? { claimed: !claimed.has(data.payload.job) } : { ok: true };
        if (data.action === 'claim' && fallback.claimed) claimed.add(data.payload.job);
        const value = action?.(data) ?? fallback;
        Promise.resolve(value).then(result => respond(data.id, result));
      }
    },
  };
  function respond(id, value) { for (const fn of listeners.get('message') || []) fn({ source: page, origin: page.location.origin, data: { source: 'agent-bridge-slack-relay', type: 'response', id, ok: true, value } }); }
  vm.runInNewContext(source, { window: page, URLSearchParams, AbortController, AbortSignal, Date: { now: () => 2000000000000 } });
  return { page, calls, sockets, messages, timers, intervals, respond,
    event: (name, value = {}) => { for (const fn of listeners.get(name) || []) fn(value); },
    configure: (options = {}) => page.agentBridgeSlack.configure({ keywords: ['hook'], projects: ['mobile'], ...options }),
    tick: () => { for (const fn of [...timers.values()]) fn(); },
    elapse: ms => { for (const [id, delay] of [...timeouts]) if (delay <= ms) { const fn = timers.get(id); timers.delete(id); timeouts.delete(id); fn(); } },
    token: value => { token = value; },
    posts: () => calls.filter(c => c.method === 'chat.postMessage') };
}
const message = (extra = {}) => ({ type: 'message', channel: 'DSELF', user: 'UTEST', ts: '2000000002.000001', text: 'hook mobile ping', ...extra });
function receipt(id, { channel, ts, thread_ts = ts } = message(), extra = {}) {
  return { id, jobs: [id], event: { channel, ts, thread_ts }, stop: false, pending: true, ...extra };
}
const requestReactions = f => f.calls.filter(c => c.method.startsWith('reactions.') && c.values.timestamp === message().ts)
  .map(c => `${c.method}:${c.values.name}`);

test('a checkpoint allows continuation in a thread too large for full context', async () => {
  const checkpoint = '2000000001.000000';
  let after = null;
  const older = Array.from({ length: 1500 }, (_, i) => message({ ts: `1999999999.${String(i).padStart(6, '0')}`, text: 'Old context' }));
  const all = [...older, message({ ts: checkpoint, text: 'Already completed' }), message({ ts: '2000000001.000001', text: 'Fresh context' }), message()];
  const f = fixture({ action: d => d.action === 'history' ? { after } : undefined,
    threadPage(values) {
      const eligible = all.filter(m => !values.oldest || Number(m.ts) >= Number(values.oldest));
      const offset = Number(values.cursor || 0), next = offset + 200;
      return { messages: eligible.slice(offset, next), response_metadata: { next_cursor: next < eligible.length ? String(next) : '' } };
    } });
  f.configure(); await settle();
  f.sockets[0].event(message({ thread_ts: '1999999999.000001' })); await settle();
  assert.match(f.page.agentBridgeSlack.status().error, /Thread too large/);
  assert.ok(!f.messages.some(m => m.action === 'run'));
  assert.deepEqual(requestReactions(f), []);

  after = checkpoint;
  const newCalls = f.calls.length;
  f.sockets[0].event(message({ ts: '2000000003.000001', thread_ts: '1999999999.000001' })); await settle();
  const calls = f.calls.slice(newCalls).filter(c => c.method === 'conversations.replies');
  assert.equal(calls.length, 1);
  assert.equal(calls[0].values.oldest, after);
  const accepted = f.messages.find(m => m.action === 'run').payload;
  assert.equal(accepted.history_after, after);
  assert.deepEqual(Array.from(accepted.messages, m => m.text), ['Fresh context', 'hook mobile ping']);
  assert.equal(f.posts().length, 1);
  f.page.agentBridgeSlack.dispose();
});

test('full thread context is deduplicated and sorted across pages and excludes future messages', async () => {
  const pages = [
    [message({ ts: '2000000001.000004', text: 'Last' }), message({ ts: '2000000001.000001', user: 'UALICE', text: 'First' })],
    [message({ ts: '2000000001.000001', user: 'UALICE', text: 'First, latest copy' }),
      message({ ts: '2000000001.000002', user: 'UALICE', text: 'Middle' }),
      message({ ts: '2000000001.000003', user: 'UJARED', text: 'Another thought' }),
      message({ ts: '2000000003.000001', user: 'UFUTURE', text: 'Future' })],
  ];
  const f = fixture({
    threadPage: values => ({ messages: pages[Number(values.cursor || 0)], response_metadata: { next_cursor: values.cursor ? '' : '1' } }),
  });
  f.configure(); await settle();
  f.sockets[0].event(message({ thread_ts: '1999999999.000001', text: 'hook what do you think of <@UJARED>?' })); await settle();
  const calls = f.calls.filter(c => c.method === 'conversations.replies');
  assert.equal(calls.length, 2);
  assert.ok(calls.every(c => !('oldest' in c.values)));
  const accepted = f.messages.find(m => m.action === 'run').payload;
  assert.equal(accepted.history_after, null);
  assert.equal(accepted.text, 'hook what do you think of <@UJARED>?');
  assert.deepEqual(Array.from(accepted.messages, m => [m.user, m.text]), [
    ['UALICE', 'First, latest copy'], ['UALICE', 'Middle'], ['UJARED', 'Another thought'], ['UTEST', 'Last'],
  ]);
  f.page.agentBridgeSlack.dispose();
});

test('a reloaded page delivers the remaining reply of a pair without duplicating the first', async () => {
  let finish;
  const keywords = ['chat', 'claude'];
  const command = message({ text: 'claude chat review the rollout', thread_ts: '2000000000.000001' });
  const pair = receipt('first', command, { jobs: ['first', 'second'] });
  const first = fixture({ action(d) {
    if (d.action === 'run') return pair;
    if (d.action === 'wait') return d.payload.job === 'second'
      ? new Promise(resolve => { finish = resolve; })
      : { job: 'first', answer: 'First review' };
  } });
  first.configure({ keywords }); await settle();
  first.sockets[0].event(command); await settle();
  assert.equal(first.calls.filter(c => c.method === 'conversations.replies').length, 1);
  assert.deepEqual(first.posts().map(c => [c.values.thread_ts, c.values.markdown_text]), [[command.thread_ts, 'First review']]);
  assert.deepEqual(requestReactions(first), ['reactions.add:eyes']);
  first.page.agentBridgeSlack.dispose();
  const next = fixture({ recovery: [pair], action(d) {
    if (d.action === 'wait') return d.payload.job === 'first' ? { skip: true } : { job: 'second', answer: 'Second review' };
    if (d.action === 'cleaned') return new Promise(() => {});
  } });
  next.configure({ keywords }); await settle();
  assert.deepEqual(next.posts().map(c => [c.values.thread_ts, c.values.markdown_text]), [[command.thread_ts, 'Second review']]);
  assert.equal(next.messages.filter(m => m.action === 'run').length, 0);
  assert.deepEqual(requestReactions(next), ['reactions.remove:eyes']);
  assert.deepEqual(next.messages.filter(m => m.action === 'cleaned').map(m => m.payload.submission), ['first']);
  finish({ job: 'second', answer: 'Old page must not send' }); await settle();
  assert.equal(first.posts().length, 1);
  next.page.agentBridgeSlack.dispose();
  const last = fixture({ recovery: [pair], action: d => d.action === 'wait' ? { skip: true } : undefined });
  last.configure({ keywords }); await settle();
  assert.equal(last.posts().length, 0);
  assert.deepEqual(requestReactions(last), ['reactions.remove:eyes']);
  assert.deepEqual(last.messages.filter(m => m.action === 'cleaned').map(m => m.payload.submission), ['first']);
  last.page.agentBridgeSlack.dispose();
});

test('bridge reconnection recovers an accepted request whose admission response was lost', async () => {
  let lost;
  const recovered = receipt('accepted');
  const f = fixture({ recovery: () => lost ? [recovered] : [], action: d => d.action === 'run'
    ? new Promise(resolve => { lost = resolve; }) : undefined });
  f.configure(); await settle();
  f.sockets[0].event(message()); await settle();
  f.configure({ error: 'Local bridge disconnected' }); f.configure(); await settle();
  // Recovery joins the accepted job even though its original request is already in the seen set.
  lost(recovered); await settle();
  assert.equal(f.posts().length, 1);
  assert.equal(f.messages.filter(m => m.action === 'run').length, 1);
  f.page.agentBridgeSlack.dispose();
});

test('only new commands from the signed-in user get a single threaded reply', async () => {
  const f = fixture(); f.configure({ keywords: ['chat', 'claude'] }); await settle();
  const socket = f.sockets[0];
  socket.event({ type: 'hello' });
  for (const extra of [{ user: 'UOTHER' }, { ts: '1999999999.000001' },
    { subtype: 'message_changed' }, { bot_id: 'BTEST' }, { app_id: 'ATEST' },
    { text: 'unknown mobile ping' }, { text: ' chat mobile ping' }, { text: 'chat ' }]) {
    socket.event(message({ text: 'chat mobile ping', ...extra }));
  }
  const requests = { DSELF: 'Chat\tMobile réponds', CPUBLIC: 'claude mobile ping', GPRIVATE: 'CHAT mobile ping' };
  const channels = Object.keys(requests);
  for (const channel of channels) {
    const command = message({ channel, text: requests[channel] });
    socket.event(command);
    socket.event(command);
  }
  await settle();
  const admitted = f.messages.filter(m => m.action === 'run').map(m => [m.payload.channel, m.payload.text]);
  assert.deepEqual(Object.fromEntries(admitted), requests);
  assert.equal(admitted.length, channels.length);
  assert.equal(f.posts().length, channels.length);
  const reactions = f.calls.filter(c => c.method.startsWith('reactions.'));
  for (const channel of channels) {
    assert.deepEqual(reactions.filter(c => c.values.channel === channel).map(c => [c.method, c.values.name, c.values.timestamp]), [
      ['reactions.add', 'eyes', message().ts], ['reactions.remove', 'eyes', message().ts],
    ]);
  }
  assert.ok(f.posts().every(p => p.values.thread_ts === '2000000002.000001'));
  assert.ok(f.posts().every(p => p.values.markdown_text === 'Test agent answer' && !('text' in p.values)));
  assert.ok(f.calls.every(c => c.options.credentials === 'same-origin' && c.options.redirect === 'error'));
  assert.ok(!JSON.stringify(f.page.agentBridgeSlack.status()).includes('xoxc'));
  assert.ok(!JSON.stringify(f.messages).includes('xoxc'));
});

test('admits queued turns before earlier answers finish and delivers each thread in order', async () => {
  const waits = [];
  const f = fixture({ action(data) {
    if (data.action === 'wait') return new Promise(resolve => waits.push(resolve));
  } });
  f.configure(); await settle();
  f.sockets[0].event(message());
  f.sockets[0].event(message({ ts: '2000000003.000001', thread_ts: '2000000002.000001' }));
  f.sockets[0].event(message({ channel: 'COTHER' }));
  await settle();
  const requests = f.messages.filter(m => m.action === 'run');
  assert.equal(requests.length, 3);
  assert.equal(waits.length, 2);
  assert.equal(requests.find(m => m.payload.ts === '2000000003.000001').payload.messages.length, 1);
  waits[0]({ job: 'one', answer: 'first' }); await settle();
  assert.equal(waits.length, 3);
  waits[1]({ job: 'two', answer: 'other channel' });
  waits[2]({ job: 'three', answer: 'same thread' }); await settle();
  assert.equal(f.posts().length, 3);
  assert.ok(f.posts().findIndex(p => p.values.markdown_text === 'first') < f.posts().findIndex(p => p.values.markdown_text === 'same thread'));
  assert.equal(f.page.agentBridgeSlack.status().pending, 0);
});

test('stop reaches the bridge while another keyword fetches history and the eyes reaction is pending', async () => {
  const stopTs = '2000000004.000001';
  let releaseHistory, releaseReaction, finishClaude;
  const f = fixture({
    threadPage({ latest }) {
      if (latest === message().ts) return new Promise(resolve => { releaseHistory = resolve; });
      return { messages: [] };
    },
    beforeReaction({ timestamp }) {
      if (timestamp === stopTs) return new Promise(resolve => { releaseReaction = resolve; });
    },
    action(data) {
      if (data.action === 'run' && data.payload.text === 'claude first') return receipt('claude-running', data.payload);
      if (data.action === 'run' && data.payload.text === 'chat stop') return receipt('stop-receipt', data.payload, { stop: true });
      if (data.action === 'wait' && data.payload.job === 'claude-running') return new Promise(resolve => { finishClaude = resolve; });
      if (data.action === 'wait' && data.payload.job === 'stop-receipt') return { job: 'stop-receipt', answer: 'Stopping chat requests in this thread.' };
    },
  });
  f.configure({ keywords: ['chat', 'claude'] }); await settle();
  const thread_ts = '2000000001.000001';
  f.sockets[0].event(message({ thread_ts, text: 'claude first' })); await settle();
  f.sockets[0].event(message({ ts: '2000000003.000001', thread_ts, text: 'chat queued' }));
  f.sockets[0].event(message({ ts: stopTs, thread_ts, text: 'chat stop' }));
  await settle();
  const submitted = () => f.messages.filter(m => m.action === 'run').map(m => m.payload.text);
  assert.deepEqual(submitted(), ['chat stop']);
  assert.deepEqual(f.posts().map(p => p.values.markdown_text), ['Stopping chat requests in this thread.']);
  assert.ok(!f.calls.some(c => c.method === 'reactions.remove' && c.values.timestamp === stopTs));
  releaseReaction();
  releaseHistory({ messages: [] }); await settle();
  assert.ok(f.calls.some(c => c.method === 'reactions.remove' && c.values.timestamp === stopTs));
  assert.deepEqual(submitted(), ['chat stop', 'claude first']);
  assert.equal(f.messages.filter(m => m.action === 'history').length, 1);
  assert.equal(f.calls.filter(c => c.method === 'conversations.replies').length, 1);
  f.sockets[0].event(message({ ts: '2000000005.000001', thread_ts, text: 'chat continue' })); await settle();
  assert.deepEqual(submitted(), ['chat stop', 'claude first', 'chat continue']);
  finishClaude({ job: 'claude-running', answer: 'Claude completed' }); await settle();
  assert.deepEqual(f.posts().map(p => p.values.markdown_text), ['Stopping chat requests in this thread.', 'Claude completed', 'Test agent answer']);
  assert.equal(f.page.agentBridgeSlack.status().pending, 0);
  f.page.agentBridgeSlack.dispose();
});

test('recovered stop acknowledgements do not wait for another provider in the thread', async () => {
  let finish;
  const f = fixture({ recovery: [
    receipt('running'),
    receipt('stop', message({ ts: '2000000003.000001', thread_ts: message().ts }), { stop: true }),
  ], action(data) {
    if (data.action === 'wait' && data.payload.job === 'running') return new Promise(resolve => { finish = resolve; });
    if (data.action === 'wait' && data.payload.job === 'stop') return { job: 'stop', answer: 'Stopping claude requests in this thread.' };
  } });
  f.configure(); await settle();
  assert.deepEqual(f.posts().map(p => p.values.markdown_text), ['Stopping claude requests in this thread.']);
  finish({ job: 'running', answer: 'Codex completed' }); await settle();
  assert.deepEqual(f.posts().map(p => p.values.markdown_text), ['Stopping claude requests in this thread.', 'Codex completed']);
  f.page.agentBridgeSlack.dispose();
});

test('one workspace leader prevents duplicate replies across tabs; another tab takes over after close', async () => {
  const manager = locks(), a = fixture({ manager }), b = fixture({ manager });
  a.configure(); b.configure(); await settle();
  assert.equal(a.sockets.length + b.sockets.length, 1);
  assert.equal(b.page.agentBridgeSlack.status().standby, true);
  assert.equal(a.intervals.size, 1);
  assert.equal(b.timers.size, 0);
  a.page.agentBridgeSlack.dispose(); await settle();
  assert.equal(b.sockets.length, 1);
  b.page.agentBridgeSlack.dispose();
});

test('reload/dispose and account changes cancel queued sends and release the socket', async () => {
  let finish;
  const f = fixture({ action: d => d.action === 'wait' ? new Promise(resolve => { finish = resolve; }) : undefined });
  f.configure(); await settle(); f.sockets[0].event(message()); await settle();
  f.token('changed'); f.event('storage', { key: 'localConfig_v2' }); await settle();
  finish({ job: 'one', answer: 'must not send' }); await settle();
  assert.equal(f.posts().length, 0);
  assert.equal(f.sockets[0].readyState, 3);
  f.page.agentBridgeSlack.dispose(); assert.equal(f.timers.size, 0);
});

test('uncertain Slack delivery is not retried and later duplicate events do not send again', async () => {
  const f = fixture({ failPost: true }); f.configure(); await settle();
  f.sockets[0].event(message()); await settle();
  f.sockets[0].close(); f.tick(); await settle();
  const socket = f.sockets.at(-1);
  assert.equal(new URL(socket.url).origin, 'wss://wss-primary.slack.com');
  socket.event(message()); await settle();
  assert.equal(f.posts().length, 1);
  assert.deepEqual(requestReactions(f), ['reactions.add:eyes', 'reactions.remove:eyes']);
});

test('a delivery claim denied by the bridge prevents sending', async () => {
  for (const cancelled of [false, true]) {
    const f = fixture({ action: d => d.action === 'wait' ? { job: 'test', answer: 'answer' } : d.action === 'claim' ? { claimed: false, cancelled } : undefined });
    f.configure(); await settle(); f.sockets[0].event(message()); await settle();
    assert.equal(f.posts().length, 0);
    assert.deepEqual(requestReactions(f), cancelled ? ['reactions.add:eyes', 'reactions.remove:eyes'] : ['reactions.add:eyes']);
    f.page.agentBridgeSlack.dispose();
  }
});

test('paired CLI failures identify each command and clear the eyes acknowledgement', async () => {
  const messageText = 'Command failed. Run the CLI directly on your computer.';
  const f = fixture({ action(d) {
    if (d.action === 'run') return receipt('chat', d.payload, { jobs: ['chat', 'claude'] });
    if (d.action === 'wait') return { job: d.payload.job, keyword: d.payload.job, error: { code: 'command_failed', message: messageText } };
  } });
  f.configure({ keywords: ['chat', 'claude'] }); await settle();
  const request = message({ text: 'chat claude mobile review this' });
  f.sockets[0].event(request); f.sockets[0].event(request); await settle();
  assert.deepEqual(f.posts().map(post => post.values.markdown_text), [`⚠️ **chat** ${messageText}`, `⚠️ **claude** ${messageText}`]);
  assert.equal(f.page.agentBridgeSlack.status().error, `claude: ${messageText}`);
  assert.deepEqual(requestReactions(f), ['reactions.add:eyes', 'reactions.remove:eyes']);
});

test('same-page storage writes and navigation events attach without polling', async () => {
  const f = fixture();
  // Real Storage methods are wrapped once and restored on disposal.
  class Storage { setItem() {} removeItem() {} clear() {} }
  const original = Storage.prototype.setItem;
  f.page.agentBridgeSlack.dispose();
  f.page.Storage = Storage;
  f.page.localStorage = new Storage();
  let loggedIn = false;
  f.page.localStorage.getItem = () => JSON.stringify({ teams: loggedIn ? { ETEST: { token: ['xoxc', 'fixture'].join('-') } } : {} });
  vm.runInNewContext(source, { window: f.page, URLSearchParams, AbortController, AbortSignal, Date: { now: () => 2000000000000 } });
  f.configure(); await settle(); assert.equal(f.sockets.length, 0);
  loggedIn = true; f.page.localStorage.setItem('localConfig_v2', 'fixture');
  await settle(); assert.equal(f.sockets.length, 1);
  f.page.location.pathname = '/client/EOTHER/COTHER'; f.event('popstate'); await settle();
  assert.equal(f.sockets[0].readyState, 3);
  f.page.agentBridgeSlack.dispose(); assert.equal(Storage.prototype.setItem, original);
});

test('a long-running request survives bridge reconnection and delivers once', async () => {
  let finish;
  const f = fixture({ action: d => d.action === 'wait'
    ? new Promise(resolve => { finish = resolve; })
    : d.action === 'claim' ? { claimed: true } : undefined });
  f.configure(); await settle(); f.sockets[0].event({ type: 'hello' });
  f.sockets[0].event(message()); await settle();
  f.elapse(15 * 60 * 1000); await settle();
  f.configure({ error: 'Local bridge disconnected. Reconnecting automatically…' });
  assert.equal(f.page.agentBridgeSlack.status().pending, 1);
  assert.equal(f.sockets[0].readyState, 1);
  assert.ok(!f.messages.some(value => value.type === 'cancel'));
  f.configure();
  assert.equal(f.page.agentBridgeSlack.status().error, null);
  finish({ job: 'test', answer: 'finished after reconnect' }); await settle();
  assert.equal(f.posts().length, 1);
  f.page.agentBridgeSlack.dispose();
});
