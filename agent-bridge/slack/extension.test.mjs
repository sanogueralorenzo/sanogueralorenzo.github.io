import assert from 'node:assert/strict';
import { readFileSync, existsSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';

const origin = 'chrome-extension://' + 'a'.repeat(32);
const manifest = JSON.parse(readFileSync(new URL('../manifest.json', import.meta.url), 'utf8'));
const job = 'b'.repeat(64);
const receipt = { id: 'c'.repeat(64), jobs: [job], event: { channel: 'CTEST', ts: '2000000001.000001', thread_ts: '2000000001.000001' }, stop: false, pending: true };
const settle = async () => { for (let i = 0; i < 10; i++) await new Promise(resolve => setImmediate(resolve)); };
function event() {
  const listeners = new Set();
  return { addListener: fn => listeners.add(fn), emit: (...args) => { for (const fn of listeners) fn(...args); } };
}
function port(name = 'slack', sender = { url: 'https://app.slack.com/client/ETEST/CTEST', tab: { id: 1 }, frameId: 0 }) {
  const sent = [], onMessage = event(), onDisconnect = event();
  return { name, sender, sent, onMessage, onDisconnect, disconnected: false,
    postMessage: data => sent.push(JSON.parse(JSON.stringify(data))),
    send: data => onMessage.emit(data),
    disconnect() { this.disconnected = true; onDisconnect.emit(); },
  };
}
function worker({ token } = {}) {
  const stored = token ? { bridgeToken: token } : {}, calls = [], levels = [], sockets = [], timers = new Map();
  let serial = 0, state = { job, status: 'queued' }, fetchOverride;
  const chrome = {
    storage: { local: {
      async setAccessLevel(value) { levels.push(value); },
      async get(key) { return { [key]: stored[key] }; },
      async set(values) { Object.assign(stored, values); },
    } }, runtime: { getURL: path => `${origin}/${path}`, getManifest: () => manifest, onConnect: event() },
  };
  class Socket {
    static OPEN = 1;
    readyState = 0;
    sent = [];
    constructor(url) { this.url = url; sockets.push(this); }
    open() { this.readyState = 1; this.onopen?.(); }
    event(value) { this.onmessage?.({ data: JSON.stringify(value) }); }
    send(value) { this.sent.push(JSON.parse(value)); }
    close() { this.readyState = 3; this.onclose?.(); }
  }
  const fetch = async (url, options) => {
    calls.push({ url, options });
    if (fetchOverride) return fetchOverride(url, options);
    if (url === `${origin}/bridge-pairing.json`) return { ok: true, async json() {
      return { code: 'synthetic_pair_code_123456', expiresAt: Date.now() + 600_000 };
    } };
    if (url.endsWith('/pair')) return { ok: true, status: 200, async json() { return { token: 't'.repeat(43) }; } };
    if (options.headers.Authorization !== `Bearer ${'t'.repeat(43)}`) return { ok: false, status: 403 };
    return { ok: true, async json() {
      if (url.endsWith('/config')) return { integrations: {slack: {keywords: ['chat', 'claude']}} };
      if (url.includes('/slack/jobs/')) return state;
      if (url.endsWith('/slack/run')) return receipt;
      if (url.endsWith('/slack/history')) return { after: '2000000001.000001' };
      return { ok: true };
    } };
  };
  const transport = readFileSync(new URL('../bridge.mjs', import.meta.url), 'utf8').replace(/export /g, '');
  const source = readFileSync(new URL('./extension/background.mjs', import.meta.url), 'utf8').replace(/export /g, '')
    .replace(/^import .*?;\n/, `const {request, subscribe} = (() => { ${transport}; return {request, subscribe}; })();\n`);
  const { connectPort, slackStatus } = vm.runInNewContext(source + '\n({ connectPort, slackStatus })', { chrome, fetch, WebSocket: Socket, URL, AbortSignal,
    setInterval: fn => { const id = ++serial; timers.set(id, { fn, interval: true }); return id; },
    setTimeout: fn => { const id = ++serial; timers.set(id, { fn }); return id; },
    clearInterval: id => timers.delete(id), clearTimeout: id => timers.delete(id),
  });
  return { connectPort, slackStatus, stored, calls, levels, sockets, timers,
    state: value => { state = { job, ...value }; }, override: fn => { fetchOverride = fn; },
    async ready() { await settle(); const socket = sockets.at(-1); socket.open(); socket.event({ type: 'settings', integrations: {slack: {keywords: ['chat', 'claude']}} }); await settle(); return socket; },
    retry() { const [id, timer] = [...timers].find(([, timer]) => !timer.interval); timers.delete(id); timer.fn(); },
  };
}

test('connecting a registered page pairs once; tokens stay in trusted extension contexts', async () => {
  assert.deepEqual(manifest.permissions, ['storage']);
  assert.deepEqual(manifest.host_permissions, ['https://app.slack.com/*', 'http://127.0.0.1/*']);
  assert.equal(manifest.web_accessible_resources, undefined);
  for (const script of manifest.content_scripts) {
    for (const file of script.js) assert.ok(existsSync(new URL(`../${file}`, import.meta.url)));
  }
  const w = worker(), page = port();
  w.connectPort(page);
  const status = w.slackStatus();
  const socket = await w.ready();
  assert.equal((await status).ready, false);
  assert.equal(w.stored.bridgeToken, 't'.repeat(43));
  assert.deepEqual(JSON.parse(JSON.stringify(w.levels)), [{ accessLevel: 'TRUSTED_CONTEXTS' }]);
  assert.equal(w.calls.filter(c => c.url.endsWith('/pair')).length, 1);
  assert.deepEqual(socket.sent[0], { type: 'authenticate', token: w.stored.bridgeToken });
  assert.equal(socket.url, 'ws://127.0.0.1:19736/events');
  assert.ok(!JSON.stringify(page.sent).includes(w.stored.bridgeToken));
  assert.ok(w.calls.every(c => c.options.credentials === 'omit' && c.options.redirect === 'error'));
});

test('persisted and stale credentials reconnect or repair without user input', async () => {
  for (const token of ['t'.repeat(43), 'stale-token']) {
    const w = worker({ token }); w.connectPort(port()); await w.ready();
    assert.equal(w.stored.bridgeToken, 't'.repeat(43));
    assert.equal(w.calls.filter(c => c.url.endsWith('/pair')).length, token === 'stale-token' ? 1 : 0);
  }
});

test('only top-level Slack pages can open a port', async () => {
  const w = worker();
  for (const client of [port('slack', { url: 'https://example.com', tab: { id: 1 }, frameId: 0 }),
    port('slack', { url: 'https://app.slack.com/client/ETEST/CTEST', tab: { id: 1 }, frameId: 1 }),
    port('popup', { url: `${origin}/${manifest.action.default_popup}` })]) {
    w.connectPort(client); assert.equal(client.disconnected, true);
  }
  assert.equal(w.calls.length, 0);
  const page = port(); w.connectPort(page); await w.ready();
  const count = w.calls.length;
  page.send({ type: 'request', id: 'invalid', action: 'poll', payload: { job: '../config' } }); await settle();
  assert.match(page.sent.at(-1).error, /Invalid Slack operation/);
  assert.equal(w.calls.length, count);
});

test('idle connections only send keepalives and Slack status is checked on demand', async () => {
  const w = worker(), page = port();
  w.connectPort(page); const socket = await w.ready();
  const count = w.calls.length;
  assert.equal(w.timers.size, 1);
  const [heartbeat] = w.timers.values();
  assert.equal(heartbeat.interval, true);
  heartbeat.fn();
  assert.deepEqual(socket.sent.at(-1), { type: 'ping' });
  assert.equal(w.calls.length, count);
  page.send({ type: 'status', status: { connected: true, error: 'CLI needs login' } });
  assert.equal(w.calls.length, count);
  const status = await w.slackStatus();
  assert.equal(status.ready, true);
  assert.equal(status.detail, 'CLI needs login');
  assert.deepEqual(w.calls.slice(count).map(call => new URL(call.url).pathname), ['/slack/status']);
  page.disconnect();
  assert.equal(w.timers.size, 0); assert.equal(socket.readyState, 3);
  const reopened = await w.slackStatus();
  assert.equal(reopened.ready, false);
  assert.equal(reopened.detail, 'Open Slack in this browser.');
  assert.deepEqual(w.calls.slice(count).map(call => new URL(call.url).pathname), ['/slack/status', '/slack/status']);
  assert.equal(w.timers.size, 0);
});

test('admission is acknowledged before completion and wait receives pushed results', async () => {
  for (const result of [{ status: 'ready', answer: 'answer' }, { status: 'failed', keyword: 'claude', error: { code: 'auth_required', message: 'Run claude auth login.' } }, { status: 'cancelled' }]) {
    const w = worker(), page = port(); w.connectPort(page); const socket = await w.ready();
    page.send({ type: 'request', id: 'admit', action: 'run', payload: { text: 'chat ping' } }); await settle();
    assert.deepEqual(page.sent.find(value => value.id === 'admit').value, receipt);
    assert.equal(w.calls.filter(c => c.url.includes('/slack/jobs/')).length, 0);
    page.send({ type: 'request', id: 'request', action: 'wait', payload: { job } }); await settle();
    w.state(result);
    socket.event({ type: 'job', hook: 'another-site', job }); await settle();
    assert.ok(!page.sent.some(value => value.id === 'request'));
    socket.event({ type: 'job', hook: 'slack', job }); await settle();
    assert.equal(w.calls.filter(c => c.url.endsWith('/slack/run')).length, 1);
    const response = page.sent.find(value => value.id === 'request');
    assert.equal(response.ok, true);
    if (result.status === 'cancelled') assert.deepEqual(response.value, { cancelled: true });
    else {
      assert.equal(response.value.answer || response.value.error.message, result.answer || result.error.message);
      assert.equal(response.value.keyword, result.keyword);
    }
  }
});

test('completion notifications during the initial snapshot deliver exactly once', async () => {
  const w = worker(), page = port(); w.connectPort(page); const socket = await w.ready();
  let release;
  w.override(async url => url.includes('/slack/jobs/')
    ? new Promise(resolve => { release = () => resolve({ ok: true, json: async () => ({ job, status: 'queued' }) }); })
    : { ok: true, json: async () => ({ job, status: 'queued' }) });
  page.send({ type: 'request', id: 'race', action: 'wait', payload: { job } }); await settle();
  w.override(async () => ({ ok: true, json: async () => ({ job, status: 'ready', answer: 'not lost' }) }));
  socket.event({ type: 'job', hook: 'slack', job });
  socket.event({ type: 'job', hook: 'slack', job }); await settle();
  assert.equal(page.sent.find(value => value.id === 'race').value.answer, 'not lost');
  release(); await settle();
  assert.equal(page.sent.filter(value => value.id === 'race').length, 1);
});

test('bridge reconnect takes pending job snapshots without rerunning commands', async () => {
  const w = worker(), page = port(); w.connectPort(page); const socket = await w.ready();
  page.send({ type: 'request', id: 'resume', action: 'wait', payload: { job } }); await settle();
  socket.close(); assert.match(page.sent.at(-1).settings.error, /disconnected/);
  assert.deepEqual(page.sent.at(-1).settings.keywords, ['chat', 'claude']);
  w.state({ status: 'ready', answer: 'finished while disconnected' });
  w.retry(); await w.ready();
  assert.equal(page.sent.find(value => value.id === 'resume').value.answer, 'finished while disconnected');
  w.state({ status: 'running' });
  page.send({ type: 'request', id: 'restart', action: 'wait', payload: { job } }); await settle();
  w.sockets.at(-1).close();
  w.override(async url => url.includes('/slack/jobs/')
    ? { ok: false, status: 404 }
    : { ok: true, json: async () => ({}) });
  w.retry(); await w.ready();
  assert.deepEqual(page.sent.find(value => value.id === 'restart').value, { cancelled: true });
  assert.equal(w.calls.filter(c => c.url.endsWith('/slack/run')).length, 0);
});
