import { randomUUID } from 'node:crypto'
import { stat } from 'node:fs/promises'
import { homedir, hostname } from 'node:os'
import { isAbsolute } from 'node:path'
import * as codex from './codex.mjs'

const providers = { codex }
if (process.argv.includes('--claude')) providers.claude = await import('./claude.mjs')
const sessions = new Map()
const turns = new Map()
const locks = new Set()
const waiting = new Set()
const requests = new Map()
const computer = hostname().split('.')[0]
let available = []
let lastScan = 0
let scanning
let revision = Date.now()
let catalog = revision
let scheduled

function notify(index = false) {
  revision++
  if (index) catalog = revision
  if (!scheduled) scheduled = setTimeout(() => {
    scheduled = null
    for (const wake of waiting) wake()
  }, 120)
}

function update(session) {
  session.title = session.title.replace(/\s+/g, ' ').trim().slice(0, 110)
  sessions.set(session.key, session)
}

async function refresh() {
  const results = await Promise.allSettled(Object.values(providers).map(api => api.list(100)))
  const previous = available
  available = []
  let changed = false
  let reading = false
  const seen = new Set()
  results.forEach((result, index) => {
    if (result.status !== 'fulfilled') return
    available.push(Object.keys(providers)[index])
    for (const s of result.value) {
      seen.add(s.key)
      const run = turns.get(s.key)
      if (run?.busy && run.local) continue
      const old = sessions.get(s.key)
      if (old?.updated > s.updated && Date.now() - old.updated < 5000) continue
      if (run && (s.busy || old?.busy)) reading = true
      if (s.updated !== old?.updated || s.busy || old?.busy) turns.delete(s.key)
      update(s)
      if (!old || old.updated !== s.updated || old.busy !== s.busy || old.title !== s.title || old.cwd !== s.cwd) changed = true
    }
  })
  for (const key of sessions.keys()) {
    if (available.includes(key.split(':')[0]) && !seen.has(key) && !turns.get(key)?.busy && Date.now() - sessions.get(key).updated > 30000) {
      changed = true
      sessions.delete(key)
      turns.delete(key)
    }
  }
  lastScan = Date.now()
  if (changed || previous.join() !== available.join()) notify(true)
  else if (reading) notify()
}

function scan() {
  scanning ??= refresh().finally(() => { scanning = null })
  return scanning
}

function wait(res) {
  return new Promise(resolve => {
    function wake() {
      clearTimeout(timer)
      waiting.delete(wake)
      res.off('close', wake)
      resolve()
    }
    const timer = setTimeout(wake, 20000)
    waiting.add(wake)
    res.on('close', wake)
  })
}

async function sync({ key, since = 0, force }, response) {
  if (!force && since === revision && Date.now() - lastScan < 18000) await wait(response)
  if (response.destroyed) return
  if (force || Date.now() - lastScan >= 18000) await scan()
  const version = revision
  const result = { version, computer, available, home: homedir() }
  if (!since || since < catalog || since > version) {
    result.sessions = Array.from(sessions.values()).sort((a, b) => b.updated - a.updated)
  }
  if (key && sessions.has(key) && (since !== version || !turns.has(key))) {
    let turn = turns.get(key)
    if (!turn) {
      const [provider, id] = key.split(':')
      const latest = await providers[provider].read(id)
      if (latest && !turns.has(key)) turns.set(key, latest)
      turn = turns.get(key)
    }
    if (turn) result.turn = snapshot(turn)
  }
  return result
}

function snapshot(run) {
  const { id, question, answer, busy, stopped, error, approvals } = run
  const prompt = approvals?.[0]
  return { id, question, answer, busy, stopped, error, approval: prompt?.text, approvalId: prompt?.id, canStop: !!run.stop && busy }
}

function begin(session, question, request) {
  const { key, cwd } = session
  let part
  const run = {
    id: request, question, cwd, busy: true, local: true, approvals: [], answer: '',
    write(item, text, replace) {
      if (!run.busy) return
      if (part !== item || replace) run.answer = ''
      part = item
      run.answer += text
      notify()
    },
    ask(text, reply) {
      run.approvals.push({ id: randomUUID(), text, reply })
      notify()
    },
    finish(error = '', stopped = false) {
      if (!run.busy) return
      run.busy = session.busy = false
      run.error = error
      run.stopped = stopped
      run.approvals = []
      run.stop = null
      session.updated = Date.now()
      notify(true)
    },
    lost() {
      run.finish('Codex disconnected. Reconnecting…')
      turns.delete(key)
      lastScan = 0
    }
  }
  turns.set(key, run)
  session.busy = true
  session.updated = Date.now()
  update(session)
  notify(true)
  return run
}

async function send({ key, provider, cwd, text, request }) {
  const question = text?.trim()
  if (!question || question.length > 32000) throw Error('Enter a message up to 32,000 characters.')
  const fresh = !key
  let session = sessions.get(key)
  if (fresh) {
    if (!available.includes(provider)) throw Error('Provider unavailable on host.')
    if (!cwd || !isAbsolute(cwd) || !(await stat(cwd)).isDirectory()) throw Error('Choose a folder on the host.')
    key = provider + ':' + await providers[provider].create(cwd)
    session = { key, cwd, title: question }
  }
  if (!session) throw Error('Refresh your sessions first.')
  if (session.busy || locks.has(key)) throw Error('This session is already working.')
  const [name, id] = key.split(':')
  locks.add(key)
  const run = begin(session, question, request)
  try {
    await providers[name].send(id, run, fresh)
    notify()
    return key
  } catch (e) {
    run.finish(e.message)
    throw e
  } finally {
    locks.delete(key)
  }
}

export async function handle(input, response) {
  const { action, key, request } = input
  if (action === 'sync') return sync(input, response)
  if (action === 'send') {
    if (!/^[a-zA-Z0-9-]{16,64}$/.test(request)) throw Error('Missing message ID.')
    if (!requests.has(request)) {
      const sent = send(input)
      requests.set(request, sent)
      setTimeout(() => requests.delete(request), 600000).unref()
    }
    const sentKey = await requests.get(request)
    return { key: sentKey }
  }
  const session = sessions.get(key)
  if (!session) throw Error('Session no longer available.')
  const run = turns.get(key)
  if (action === 'archive' && key.startsWith('codex:') && !session.busy) {
    await codex.archive(key.split(':')[1])
    sessions.delete(key)
    turns.delete(key)
    notify(true)
  } else if (action === 'rename' && input.text?.trim()) {
    const [name, id] = key.split(':')
    const title = input.text.trim().slice(0, 100)
    await providers[name].rename(id, title)
    session.title = title
    notify(true)
  } else if (action === 'stop' && run?.stop && run.id === input.turn) {
    await run.stop()
  } else if (action === 'approve' && run?.approvals?.length && run.approvals[0].id === input.approvalId) {
    run.approvals.shift().reply(input.allow === true)
    notify()
  } else throw Error('This action is no longer available.')
  return {}
}
