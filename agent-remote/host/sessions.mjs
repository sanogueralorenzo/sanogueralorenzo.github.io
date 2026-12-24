import { isDeepStrictEqual } from 'node:util'
import { hostname } from 'node:os'
import { conversations } from './home.mjs'
import { canStop, liveTurn, notification, snapshot } from './turns.mjs'
import { attach } from './sharing.mjs'
import { route } from './route.mjs'
import { codex } from './codex.mjs'
import { sameGoal } from './codex/goals.mjs'
import { changes, directoryVersion, notify, turnUpdate } from './updates.mjs'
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
const requests = new Map()
const computer = hostname().split('.')[0]
let available = []
const scanning = new Map()

for (const [name, api] of Object.entries(providers)) {
  if (!api.events) continue
  api.events.on('goal', (id, goal) => updateGoal(name + ':' + id, goal))
  api.events.on('queue', id => refreshQueue(api, id, turns.get(name + ':' + id)))

  api.events.on('activity', (id, turnId) => {
    const key = name + ':' + id
    const session = sessions.get(key)
    const run = turns.get(key)
    if (!session || (run?.local && run.busy)) return
    if (turnId) {
      const next = begin(session, '', turnId)
      api.track(id, next, turnId)
      if (run?.queue?.length) refreshQueue(api, id, next)
      return
    }
    turns.delete(key)
    session.busy = session.waiting = false
    session.updated = Date.now()
    notify(null, true)
  })
}

async function refreshQueue(api, id, run) {
  if (!run?.busy && !run?.stopped) return
  const pending = api.queued(id)
  run.pendingQueue = pending
  const queue = await pending.catch(() => undefined)
  if (run.pendingQueue !== pending) return
  run.pendingQueue = null
  run.queue = queue
  notify(run, !run.busy)
}

function updateGoal(key, goal) {
  if (!sessions.has(key) || sameGoal(goals.get(key), goal)) return
  if (goal) goals.set(key, goal)
  else goals.delete(key)
  notify(turns.get(key), !sessions.get(key).busy)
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
  const reload = !current || (!current.local && (force || session.busy))
  const turn = reload ? await api.read(id) ?? current : current
  const includeQueue = api.queued && (turn?.busy || turn?.stopped)
  const cached = !force && current?.id === turn?.id && (current?.pendingQueue || current?.queue)
  const queue = includeQueue ? await (cached || api.queued(id)) : undefined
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

function continues(key, run) {
  return !!(run?.local && !run.stopped && (run.pendingQueue || run.queue?.length ||
    !run.error && goals.get(key)?.status === 'active'))
}

async function* homeUpdates(response, version) {
  await scan()
  while (!response.destroyed) {
    const watching = [...turns].some(([key, run]) => run.local && (run.busy || continues(key, run)))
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
  let watcher
  let changed = false
  try {
    while (!response.destroyed) {
      changed = false
      const run = await readTurn(key, force)
      if (response.destroyed) return
      force = false
      if (run !== turns.get(key)) continue
      const session = sessions.get(key)
      const goal = goals.get(key)
      const version = run?.version
      const busy = run?.busy || session.busy
      const watching = busy || continues(key, run)
      if (busy && !run?.local && !watcher) {
        watcher = providers[name].watchTurn?.(id, () => {
          changed = true
          notify()
        })
      }
      if (attention) {
        if (!watching || run?.approvals?.length) {
          yield run && !run.stopped ? notification(run) : {}
          return
        }
      } else {
        const turn = run && snapshot(run)
        const update = turnUpdate(previous, turn, goal)
        previous = { turn, goal }
        yield { ...info(), session, ...update, watching }
        if (!watching) return
      }
      function ready() {
        if (changed || run !== turns.get(key) || session !== sessions.get(key)) return true
        if (attention) return run?.approvals?.length || (!session.busy && !run?.busy && !continues(key, run))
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

async function withLock(key, action) {
  if (locks.has(key)) throw Error('Another change is in progress. Review and try again.')
  locks.add(key)
  try {
    return await action()
  } finally {
    locks.delete(key)
  }
}

async function changeGoal(session, input) {
  const { key } = session
  const [name, id] = key.split(':')
  const api = providers[name]
  if (!api?.changeGoal) throw Error('This goal action is unavailable.')
  if (input.action === 'resumeGoal' && !session.busy && !await api.resume(id)) {
    throw Error('Another client owns this thread.')
  }
  const goal = await api.changeGoal(id, input)
  updateGoal(key, goal)
  return { goal }
}

async function changeQueue(run, input) {
  const [name, id] = input.key.split(':')
  const hasPrompt = !!run.question
  const text = await providers[name].changeQueue(id, input)
  if (input.action === 'steer' && hasPrompt) {
    run.steers.push(text)
    notify(run)
  }
  return {}
}

async function send(input, response) {
  const { action, key, request, turn, shared } = input
  const { api, provider, project, question, goal } = route(input, providers)
  const current = sessions.get(key)
  if (key && !current) throw Error('That thread is unavailable. Describe the work again.')
  const content = shared && await attach(shared)
  if (response.destroyed) throw Error('Disconnected before sending.')
  if (goal?.action === 'showGoal') {
    const saved = await api.goal(key.split(':')[1])
    if (!saved) throw Error('No goal is set for this conversation.')
    return { key, goal: saved }
  }
  if (goal && (goal.action !== 'setGoal' || current?.busy)) {
    await withLock(key, () => changeGoal(current, goal))
    return { key }
  }
  const prompt = content ? question + '\n\n' + content.text : question
  if (action === 'queue' && !goal) {
    const run = turns.get(key)
    if (!api.queue || !canStop(run) || run.id !== turn)
      throw Error('That turn ended. Review your draft before sending a new message.')
    const id = key.split(':')[1]
    await api.queue(id, prompt, request, content?.image)
    return { key }
  }
  const session = current ?? await createSession(api, provider, project, goal?.text ?? prompt)
  await startTurn(session, prompt, request, { fresh: !key, image: content?.image, goal })
  return { key: session.key }
}

async function createSession(api, provider, project, title) {
  checkFolder(project)
  const id = await api.create(project)
  return { key: provider + ':' + id, cwd: project, title }
}

async function startTurn(session, question, request, options) {
  const { key } = session
  if (session.busy) throw Error('This session is already working.')
  const [name, id] = key.split(':')
  const api = providers[name]
  return withLock(key, async () => {
    if (!options.fresh && api.resume && !await api.resume(id)) {
      throw Error('Another Codex client owns this thread. Go back to send a separate request.')
    }
    const previous = turns.get(key)
    const run = begin(session, question, request)
    try {
      await api.send(id, run, options)
      notify(run)
    } catch (e) {
      run.finish(e.message)
      if (options.goal) {
        if (previous) turns.set(key, previous)
        else turns.delete(key)
        if (options.fresh) sessions.delete(key)
      }
      throw e
    }
  })
}

async function deliver(input, response) {
  const { request } = input
  if (!/^[a-zA-Z0-9-]{16,64}$/.test(request)) throw Error('Missing message ID.')
  if (!requests.has(request)) {
    if (input.action === 'receipt') throw Error('Delivery unconfirmed. Your draft is still here.')
    requests.set(request, send(input, response))
    setTimeout(() => requests.delete(request), 600000).unref()
  }
  const sent = await requests.get(request)
  return { session: sessions.get(sent.key), goal: sent.goal }
}

export async function handle(input, response) {
  const { action, key } = input
  if (action === 'home') {
    await scan()
    return home(input.homeVersion)
  }
  if (['send', 'queue', 'receipt'].includes(action)) return deliver(input, response)
  const session = sessions.get(key)
  if (!session) throw Error('Session no longer available.')
  if (['pauseGoal', 'resumeGoal', 'editGoal', 'clearGoal'].includes(action)) {
    return withLock(key, () => changeGoal(session, input))
  }
  const run = turns.get(key)
  if (action === 'approve' && run?.approve) {
    run.approve(input.approvalId, input.allow)
    return {}
  }
  if (!run || run.id !== input.turn) throw Error('This action is no longer available.')
  if (action === 'stop' && canStop(run)) {
    await run.stop()
    if (!run.local) {
      turns.delete(key)
      notify(run)
    }
    return {}
  }
  const editable = canStop(run) || (run.stopped && action !== 'steer')
  if (editable && input.queuedId && ['removeQueued', 'editQueued', 'steer'].includes(action)) {
    return withLock(key + ':' + input.queuedId, () => changeQueue(run, input))
  }
  throw Error('This action is no longer available.')
}
