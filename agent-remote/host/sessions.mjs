import { isDeepStrictEqual } from 'node:util'
import { hostname } from 'node:os'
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
const goals = new Map()
const locks = new Set()
const waiters = new Set()
const requests = new Map()
const computer = hostname().split('.')[0]
let available = []
const scanning = new Map()
let revision = Date.now()
let directoryVersion = revision
let scheduled
const batchMs = 120

for (const [name, api] of Object.entries(providers)) {
  if (!api.events) continue
  api.events.on('goal', (id, goal) => updateGoal(name + ':' + id, goal))
  api.events.on('queue', id => {
    const run = turns.get(name + ':' + id)
    if (run) {
      run.queue = undefined
      notify(run)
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
    notify(null, true)
  })
}

function updateGoal(key, goal) {
  if (!sessions.has(key)) return
  const previous = goals.get(key)
  if (previous?.createdAt === goal?.createdAt && previous?.status === goal?.status &&
      previous?.objective === goal?.objective) return
  if (goal) goals.set(key, goal)
  else goals.delete(key)
  notify(turns.get(key))
}

function notify(run, recents = false) {
  revision++
  if (run) run.version = revision
  if (recents) directoryVersion = revision
  if (waiters.size && !scheduled) scheduled = setTimeout(() => {
    scheduled = null
    for (const wake of waiters) wake()
  }, batchMs)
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
    if (run?.local && run.stopped && !s.busy && old.updated > s.updated) s.updated = old.updated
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
      goals.delete(key)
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
  const includeQueue = api.queued && (turn?.busy || turn?.stopped)
  const cached = !force && current?.id === turn?.id && current?.queue
  const queue = includeQueue ? cached || await api.queued(id) : undefined
  if (turns.get(key) !== current || current?.version !== version) return readTurn(key, false)
  if (includeQueue) turn.queue = queue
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

async function* changes(response, ready) {
  while (!response.destroyed && !ready()) {
    await wait(response, 45000, ready)
    if (!response.destroyed && !ready()) yield null
  }
}

function queueHandoff(key, run, response) {
  if (!run?.local || run.stopped || response.destroyed) return
  const activeGoal = goals.get(key)?.status === 'active'
  if (run.busy && run.question || !run.busy && !activeGoal && run.queue?.length === 0) return
  if (!providers[key.split(':')[0]].queued) return
  const elapsed = Date.now() - sessions.get(key).updated
  const limit = !run.busy && (activeGoal || run.queue?.length) ? 1000 : batchMs
  if (elapsed < limit) return wait(response, limit - elapsed, () => turns.get(key) !== run || run.busy && run.question)
}

async function* homeUpdates(response, version) {
  await scan()
  while (!response.destroyed) {
    for (const [key, run] of turns) {
      const handoff = queueHandoff(key, run, response)
      if (handoff) await handoff
    }
    if (response.destroyed) return
    const watching = [...turns.values()].some(run => run.local && run.busy)
    const result = home(version)
    version = result.version
    yield { ...result, watching }
    if (!watching) return
    yield* changes(response, () => directoryVersion !== version)
  }
}

export async function* updates({ action, key, force, homeVersion }, response) {
  const attention = action === 'attention'
  if (action === 'watch' && !key) return yield* homeUpdates(response, homeVersion)
  if (!key) throw Error('Missing thread.')
  const [name, id] = key.split(':')
  if (!providers[name]) throw Object.assign(Error('This agent is no longer configured.'), { status: 404 })
  if (force || !sessions.has(key)) await scan([name])
  const api = providers[name]
  if (api.goal && !attention && sessions.has(key)) updateGoal(key, await api.goal(id))
  let previous
  let previousGoal
  let watcher
  let changed = false
  try {
    while (!response.destroyed) {
      changed = false
      const run = await readTurn(key, force)
      const handoff = queueHandoff(key, run, response)
      if (handoff) await handoff
      if (response.destroyed) return
      force = false
      if (run !== turns.get(key)) continue
      const session = sessions.get(key)
      const goal = goals.get(key)
      const version = run?.version
      const busy = run?.busy || session.busy
      if (busy && !run?.local && !watcher) {
        watcher = providers[name].watchTurn?.(id, () => {
          changed = true
          notify()
        })
      }
      if (attention) {
        if (!busy || run?.approvals?.length) {
          yield run && !run.stopped ? notification(run) : {}
          return
        }
      } else {
        const turn = run && snapshot(run)
        const append = !!turn && previous?.id === turn.id && previous.queue === turn.queue &&
          previousGoal === goal && turn.answer.startsWith(previous.answer)
        const data = append ? { ...turn, queue: undefined, answer: turn.answer.slice(previous.answer.length) } : turn
        previous = turn
        previousGoal = goal
        yield { ...info(), session, goal: append ? undefined : goal, turn: data, append, watching: !!busy }
        if (!busy) return
      }
      function ready() {
        if (changed || run !== turns.get(key) || session !== sessions.get(key)) return true
        if (attention) return run ? !run.busy || run.approvals?.length : !session.busy
        return version !== run?.version || goal !== goals.get(key)
      }
      yield* changes(response, ready)
    }
  } finally {
    watcher?.close()
  }
}

function begin(session, question, request) {
  const { key } = session
  const run = liveTurn(session, question, request, notify, () => turns.delete(key))
  turns.set(key, run)
  sessions.set(key, session)
  return run
}

async function changeGoal(session, input, fresh = false) {
  const { key } = session
  const [name, id] = key.split(':')
  const api = providers[name]
  if (!api?.changeGoal || locks.has(key)) throw Error('This goal action is unavailable.')
  locks.add(key)
  try {
    const starting = input.action === 'startGoal' || input.action === 'resumeGoal'
    if (starting && !fresh && !session.busy && !await api.resume(id)) throw Error('Another client owns this thread.')
    const goal = await api.changeGoal(id, input)
    updateGoal(key, goal)
    return { key, goal }
  } finally {
    locks.delete(key)
  }
}

async function send(input, response) {
  const target = await route(input, providers, scan)
  if (target.summary || target.choices) return target
  if (response.destroyed) throw Error('Disconnected before sending.')
  const { action, request, turn, shared } = input
  const { key, api, provider, automatic, inspect, folder } = target
  let { question } = target
  if (key && (automatic || inspect)) {
    const current = await readTurn(key, true)
    if (response.destroyed) throw Error('Disconnected before sending.')
    if (inspect) return { key, inspect, turn: current && snapshot(current) }
    if (current?.busy) return { key, turn: snapshot(current), text: question }
  }
  const content = shared && await attach(shared)
  if (content) question += '\n\n' + content.text
  if (action === 'queue') {
    const run = turns.get(key)
    if (!api.queue || !run?.busy || !run.stop || run.id !== turn)
      throw Error('That turn ended. Review your draft before sending a new message.')
    const id = key.split(':')[1]
    await api.queue(id, question, request, content?.image)
    run.queue = undefined
    notify(run)
    return { key }
  }
  const session = sessions.get(key)
  if (key) {
    if (!session) throw Error('That thread is unavailable. Describe the work again.')
    if (action === 'startGoal') return changeGoal(session, input)
    if (await startTurn(session, question, request, false, content?.image)) return { key }
    if (!automatic) throw Error('Another Codex client owns this thread. Go back to send a separate request.')
  }
  const cwd = session?.cwd ?? folder ?? workspace
  checkFolder(cwd)
  const fresh = { key: provider + ':' + await api.create(cwd), cwd, title: question, updated: Date.now() }
  if (action === 'startGoal') {
    sessions.set(fresh.key, fresh)
    return changeGoal(fresh, { action, text: question }, true)
  }
  await startTurn(fresh, question, request, true, content?.image)
  return { key: fresh.key, writerConflict: !!session }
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
  if (action === 'home') {
    await scan()
    return home(input.homeVersion)
  }
  if (['send', 'queue', 'startGoal', 'receipt'].includes(action)) {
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
  if (['pauseGoal', 'resumeGoal', 'editGoal', 'clearGoal'].includes(action)) return changeGoal(sessions.get(key), input)
  const run = turns.get(key)
  if (action === 'stop' && run?.busy && run.stop && run.id === input.turn) {
    await run.stop()
    if (!run.local) {
      turns.delete(key)
      notify(run)
    }
  } else if (['removeQueued', 'editQueued', 'steer'].includes(action) && input.queuedId && run && run.id === input.turn &&
      (run.busy && run.stop || run.stopped && action !== 'steer')) {
    const [name, id] = key.split(':')
    try {
      const hasPrompt = !!run.question
      const text = await providers[name].changeQueue(id, input)
      if (action === 'steer' && hasPrompt) run.steers.push(text)
    } finally {
      run.queue = undefined
      notify(run)
    }
  } else if (action === 'approve' && run?.approve) {
    run.approve(input.approvalId, input.allow)
  } else throw Error('This action is no longer available.')
  return {}
}
