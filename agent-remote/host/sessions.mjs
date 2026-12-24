import { isDeepStrictEqual } from 'node:util'
import { hostname } from 'node:os'
import { watchHistory } from './changes.mjs'
import { conversations } from './home.mjs'
import { liveTurn, notification, snapshot } from './turns.mjs'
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
const scanning = new Map()
let revision = Date.now()
let directoryVersion = revision
let scheduled
let subscribers = 0
let stopWatching
let rescan
const dirty = new Set()

function historyChanged(key) {
  if (!subscribers) return
  const run = turns.get(key)
  if (run?.local && run.busy) return
  dirty.add(key)
  rescan ??= setTimeout(async () => {
    rescan = null
    const keys = [...dirty]
    dirty.clear()
    const names = [...new Set(keys.map(key => key.split(':')[0]))]
    await Promise.all(names.map(name => scanning.get(name)))
    if (!subscribers) return
    await scan(names)
    for (const key of keys) {
      const run = turns.get(key)
      if (run && !run.local) {
        turns.delete(key)
        notify()
      }
    }
  }, 1000)
}

for (const [name, api] of Object.entries(providers)) {
  if (!api.events) continue
  api.events.on('history', id => historyChanged(id ? name + ':' + id : name))
  api.events.on('queue', id => {
    const run = turns.get(name + ':' + id)
    if (run) {
      run.queued = undefined
      notify(run)
    }
  })

  api.events.on('activity', (id, turnId) => {
    const key = name + ':' + id
    const session = sessions.get(key)
    const run = turns.get(key)
    if (!session) return historyChanged(key)
    if (run?.local && run.busy) return
    if (turnId) {
      api.track(id, begin(session, '', turnId), turnId)
      return
    }
    turns.delete(key)
    session.busy = session.waiting = false
    session.updated = Date.now()
    notify(null, true)
  })
}

function notify(run, recents = false) {
  revision++
  if (run) run.version = revision
  if (recents) directoryVersion = revision
  if (waiters.size && !scheduled) scheduled = setTimeout(() => {
    scheduled = null
    for (const wake of waiters) wake()
  }, 120)
}

async function refresh(name) {
  const history = await providers[name].list().catch(() => null)
  const online = history !== null
  if (online !== available.includes(name)) {
    available = Object.keys(providers).filter(id => id === name ? online : available.includes(id))
    notify(null, true)
  }
  if (!history) return
  let changed = false
  const seen = new Set()
  for (const s of history) {
    seen.add(s.key)
    const run = turns.get(s.key)
    const old = sessions.get(s.key)
    const recent = old?.updated > s.updated && Date.now() - old.updated < 5000
    if (recent || (run?.busy && run.local)) {
      if (s.title !== old.title || s.pinned !== old.pinned) {
        old.pinned = s.pinned
        old.title = s.title
        notify(run, true)
      }
      continue
    }
    if (isDeepStrictEqual(old, s)) continue
    if (old?.updated !== s.updated || old?.busy !== s.busy) turns.delete(s.key)
    else if (run?.busy) notify(run)
    sessions.set(s.key, s)
    changed = true
  }
  for (const [key, session] of sessions) {
    if (key.startsWith(name + ':') && !seen.has(key) && !turns.get(key)?.busy && Date.now() - session.updated > 30000) {
      changed = true
      sessions.delete(key)
      turns.delete(key)
    }
  }
  if (changed) notify(null, true)
}

async function scan(names = Object.keys(providers)) {
  await Promise.all(names.map(name => {
    if (!scanning.has(name)) scanning.set(name, refresh(name).finally(() => scanning.delete(name)))
    return scanning.get(name)
  }))
  return { sessions, available }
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
  const current = turns.get(key)
  const session = sessions.get(key)
  const version = current?.version
  let turn = current
  if (!turn || (!turn.local && (force || session.busy))) turn = await api.read(id) ?? current
  if (api.hasQueue && turn?.busy && turn.queued == null) {
    const queued = await api.hasQueue(id)
    if (current?.version === version) turn.queued = queued
  }
  if (turns.get(key) !== current || current?.version !== version) return turns.get(key)
  if (turn === current || (current && isDeepStrictEqual(snapshot(current), snapshot(turn)))) return current
  const busyChanged = api.track && session.busy !== turn.busy
  if (busyChanged) {
    session.busy = turn.busy
    if (!session.busy) session.waiting = false
  }
  turns.set(key, turn)
  notify(turn, busyChanged)
  return turn
}

function info() {
  const labels = Object.fromEntries(available.map(id => [id, providerLabel(id)]))
  return { computer, available: labels, workspace, defaultProvider }
}

function home(version) {
  const result = { ...info(), version: directoryVersion }
  if (version !== directoryVersion) result.home = conversations(sessions.values(), available)
  return result
}

export async function* updates({ action, key, force, homeVersion }, response) {
  const attention = action === 'attention'
  if (attention && !key) throw Error('Missing thread.')
  if (subscribers === 0) stopWatching = watchHistory(historyChanged)
  subscribers++
  try {
    if (!key || force || !sessions.has(key)) await scan()
    let previous
    while (!response.destroyed) {
      const run = key ? await readTurn(key, force) : undefined
      if (response.destroyed) return
      force = false
      const session = sessions.get(key)
      const version = run?.version
      const directory = directoryVersion
      const needsAttention = () => run ? !run.busy || run.approvals?.length : !session.busy
      if (!key) {
        yield home(homeVersion)
        homeVersion = directory
      } else if (attention) {
        if (needsAttention()) {
          yield run && !run.stopped ? notification(run) : {}
          return
        }
      } else {
        const turn = run && snapshot(run)
        const append = !!turn && previous?.id === turn.id && turn.answer.startsWith(previous.answer)
        const data = append ? { ...turn, answer: turn.answer.slice(previous.answer.length) } : turn
        previous = turn
        yield { ...info(), session, turn: data, append }
      }
      function ready() {
        if (!key) return directory !== directoryVersion
        if (run !== turns.get(key) || session !== sessions.get(key)) return true
        if (attention) return needsAttention()
        return version !== run?.version
      }
      while (!response.destroyed && !ready()) {
        await wait(response, 40000, ready)
        if (!response.destroyed && !ready()) yield null
      }
    }
  } finally {
    subscribers--
    if (subscribers === 0) {
      stopWatching()
      clearTimeout(rescan)
      rescan = null
      dirty.clear()
    }
  }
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
    notify(run)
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
    notify(run)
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
      notify(run)
    }
  } else if (action === 'approve' && run?.approve) {
    run.approve(input.approvalId, input.allow)
  } else throw Error('This action is no longer available.')
  return {}
}
