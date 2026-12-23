import { isDeepStrictEqual } from 'node:util'
import { hostname } from 'node:os'
import { conversations } from './home.mjs'
import { liveTurn, snapshot } from './turns.mjs'
import { attach } from './sharing.mjs'
import { route } from './route.mjs'
import { codex } from './codex.mjs'
import { checkFolder, defaultProvider, homes, providerLabel, workspace } from './config.mjs'

const providers = Object.create(null)
for (const [name, home] of homes) {
  const create = name.startsWith('codex') ? codex : (await import('./claude.mjs')).claude
  providers[name] = create(name, home)
}
export const dictate = providers.codex.dictate
const sessions = new Map()
const turns = new Map()
const locks = new Set()
const waiters = new Set()
const requests = new Map()
const computer = hostname().split('.')[0]
let available = []
let scanning
let revision = Date.now()
let recentRevision = revision
let viewVersion = revision
let scheduled

for (const [name, api] of Object.entries(providers)) {
  if (!api.events) continue
  api.events.on('queue', id => {
    const run = turns.get(name + ':' + id)
    if (run) {
      run.queued = undefined
      notify()
    }
  })

  api.events.on('activity', (id, turnId) => {
    const key = name + ':' + id
    const session = sessions.get(key)
    const run = turns.get(key)
    if (!session || (run?.local && run.busy)) return
    if (turnId) {
      api.track(id, begin(session, '', turnId), turnId)
      return
    }
    turns.delete(key)
    session.busy = session.waiting = false
    session.updated = Date.now()
    notify(true)
  })
}

function notify(recents = false) {
  revision++
  if (recents) recentRevision = revision
  if (!scheduled) scheduled = setTimeout(() => {
    scheduled = null
    for (const wake of waiters) wake()
  }, 120)
}

async function refresh() {
  const names = Object.keys(providers)
  const results = await Promise.allSettled(names.map(name => providers[name].list()))
  const previous = available
  available = []
  let changed = false
  let reading = false
  const seen = new Set()
  results.forEach((result, index) => {
    if (result.status !== 'fulfilled') return
    available.push(names[index])
    for (const s of result.value) {
      seen.add(s.key)
      const run = turns.get(s.key)
      const old = sessions.get(s.key)
      if (run?.busy && run.local) {
        if (s.title !== old.title || s.pinned !== old.pinned) {
          old.pinned = s.pinned
          old.title = s.title
          changed = true
        }
        continue
      }
      if (old?.updated > s.updated && Date.now() - old.updated < 5000) continue
      if (run && (s.busy || old?.busy)) reading = true
      if (s.updated !== old?.updated || s.busy || old?.busy) turns.delete(s.key)
      sessions.set(s.key, s)
      if (!old || old.updated !== s.updated || old.busy !== s.busy || old.waiting !== s.waiting || old.title !== s.title || old.cwd !== s.cwd || old.pinned !== s.pinned) changed = true
    }
  })
  for (const [key, session] of sessions) {
    if (available.includes(key.split(':')[0]) && !seen.has(key) && !turns.get(key)?.busy && Date.now() - session.updated > 30000) {
      changed = true
      sessions.delete(key)
      turns.delete(key)
    }
  }
  if (changed || previous.join() !== available.join()) notify(true)
  else if (reading) notify()
  return { sessions, available }
}

function scan() {
  scanning ??= refresh().finally(() => { scanning = null })
  return scanning
}

function wait(res, timeout, ready) {
  return new Promise(resolve => {
    function wake() {
      if (ready()) finish()
    }
    function finish() {
      clearTimeout(timer)
      waiters.delete(wake)
      res.off('close', finish)
      resolve()
    }
    const timer = setTimeout(finish, timeout)
    waiters.add(wake)
    res.on('close', finish)
  })
}

async function readTurn(key, force) {
  const [provider, id] = key.split(':')
  const api = providers[provider]
  if (!sessions.has(key) && api?.find) {
    const session = await api.find(id)
    if (session) sessions.set(session.key, session)
  }
  if (!sessions.has(key)) {
    if (api && !available.includes(provider)) throw Error('Agent unavailable on host.')
    throw Object.assign(Error('Thread no longer available. Describe the work again.'), { status: 404 })
  }
  let turn = turns.get(key)
  if (!turn || (!turn.local && (force || sessions.get(key).busy))) {
    const latest = await api.read(id)
    if (latest && turns.get(key) === turn) {
      latest.view = turn?.view
      turns.set(key, latest)
      const session = sessions.get(key)
      if (api.track && session && session.busy !== latest.busy) {
        session.busy = latest.busy
        if (!session.busy) session.waiting = false
        notify(true)
      }
    }
    turn = turns.get(key)
  }
  if (api.hasQueue && turn?.busy && turn.queued == null) {
    const version = revision
    const queued = await api.hasQueue(id)
    if (version === revision) turn.queued = queued
    turn = turns.get(key)
  }
  return turn
}

function update(session, run, since) {
  const turn = snapshot(run)
  const previous = run.view
  if (!previous || !isDeepStrictEqual(turn, previous.turn) || !isDeepStrictEqual(session, previous.session)) {
    run.view = { version: ++viewVersion, turn, session: { ...session } }
  }
  const { version } = run.view
  if (since === version && run.busy) return
  if (since === previous?.version && previous.turn.id === turn.id && turn.answer.startsWith(previous.turn.answer)) {
    return { session, version, turn: { ...turn, answer: turn.answer.slice(previous.turn.answer.length) }, append: true }
  }
  return { session, version, turn }
}

async function observe({ action, key, force, since = 0 }, response) {
  const attention = action === 'attention'
  const deadline = Date.now() + 45000
  while (!response.destroyed) {
    const run = await readTurn(key, force)
    if (response.destroyed) return
    const session = sessions.get(key)
    const remaining = deadline - Date.now()
    if (attention) {
      if (run?.stopped || (!run && !session.busy)) return { done: true }
      if (run && (!run.busy || run.approvals?.length)) return { done: true, turn: snapshot(run) }
      if (remaining <= 0) return {}
    } else {
      if (!run && !session.busy) return { session }
      const change = run && update(session, run, since)
      if (change) return change
      if (remaining <= 0) return { session, version: since }
    }
    const before = revision
    await wait(response, run?.local ? remaining : Math.min(2000, remaining), () =>
      turns.get(key) !== run || (attention ? run?.approvals?.length || run?.busy === false : revision !== before))
  }
}

async function sync(input, response) {
  const { key, force, homeVersion } = input
  if (!key || force || !sessions.has(key)) await scan()
  if (response.destroyed) return
  const data = key && await observe(input, response)
  if (response.destroyed || input.action === 'attention') return data
  const labels = Object.fromEntries(available.map(id => [id, providerLabel(id)]))
  const result = { computer, available: labels, workspace, defaultProvider }
  if (key) return { ...result, ...data }
  if (homeVersion !== recentRevision) result.home = conversations(sessions.values(), available)
  result.version = recentRevision
  return result
}

function begin(session, question, request) {
  const { key } = session
  const run = liveTurn(session, question, request, notify, () => turns.delete(key))
  turns.set(key, run)
  sessions.set(key, session)
  return run
}

async function send(input, response) {
  const target = await route(input, providers, scan)
  if (target.summary || target.choices) return target
  if (response.destroyed) throw Error('Disconnected before sending.')
  const { action, request, turn, shared } = input
  const { key, api, provider, automatic, inspect, folder } = target
  let { question } = target
  if (key && (automatic || inspect)) {
    const current = await sync({ key }, response)
    if (!current) throw Error('Disconnected before sending.')
    if (inspect) return { key, inspect, turn: current.turn }
    if (current.turn?.busy) return { key, turn: current.turn, text: question }
  }
  const content = shared && await attach(shared)
  if (content) question += '\n\n' + content.text
  if (action === 'steer' || action === 'queue') {
    const run = turns.get(key)
    if (!api.steer || !run?.busy || !run.stop || run.id !== turn)
      throw Error('That turn ended. Review your draft before sending a new message.')
    const id = key.split(':')[1]
    if (action === 'queue') {
      await api.queue(id, question, request, content?.image)
      run.queued = true
    } else {
      await api.steer(id, turn, question, request, content?.image)
      run.steers.push(question)
    }
    notify()
    return { key }
  }
  const session = sessions.get(key)
  if (key) {
    if (!session) throw Error('That thread is unavailable. Describe the work again.')
    if (await startTurn(session, question, request, false, content?.image)) return { key }
    if (!automatic) throw Error('Another Codex client owns this thread. Go back to send a separate request.')
  }
  const cwd = session?.cwd ?? folder ?? workspace
  checkFolder(cwd)
  const newKey = provider + ':' + await api.create(cwd)
  await startTurn({ key: newKey, cwd, title: question }, question, request, true, content?.image)
  return { key: newKey, writerConflict: !!session }
}

async function startTurn(session, question, request, fresh, image) {
  const { key } = session
  if (session.busy || locks.has(key)) throw Error('This session is already working.')
  const [name, id] = key.split(':')
  const api = providers[name]
  locks.add(key)
  let run
  try {
    if (!fresh && api.resume && !await api.resume(id)) return false
    run = begin(session, question, request)
    await api.send(id, run, fresh, image)
    notify()
    return true
  } catch (e) {
    run?.finish(e.message)
    throw e
  } finally {
    locks.delete(key)
  }
}

export async function handle(input, response) {
  const { action, key, request } = input
  if (action === 'sync' || action === 'attention') return sync(input, response)
  if (action === 'send' || action === 'steer' || action === 'queue' || action === 'receipt') {
    if (!/^[a-zA-Z0-9-]{16,64}$/.test(request)) throw Error('Missing message ID.')
    if (!requests.has(request)) {
      if (action === 'receipt') throw Error('Delivery unconfirmed. Your draft is still here.')
      const sent = send(input, response)
      requests.set(request, sent)
      setTimeout(() => requests.delete(request), 600000).unref()
    }
    const { key: thread, choices, ...result } = await requests.get(request)
    return { ...result, session: sessions.get(thread), choices: choices?.map(({ key, title }) => ({ key, title })) }
  }
  if (!sessions.has(key)) throw Error('Session no longer available.')
  const run = turns.get(key)
  if (action === 'stop' && run?.busy && run.stop && run.id === input.turn) {
    await run.stop()
    if (!run.local) {
      turns.delete(key)
      notify()
    }
  } else if (action === 'approve' && run?.approve) {
    run.approve(input.approvalId, input.allow)
  } else throw Error('This action is no longer available.')
  return {}
}
