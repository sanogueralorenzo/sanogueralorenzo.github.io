import { randomUUID } from 'node:crypto'
import { existsSync, rmSync, writeFileSync } from 'node:fs'
import { homedir, hostname } from 'node:os'
import { join } from 'node:path'
import { projectList } from './projects.mjs'
import { attach } from './sharing.mjs'
import { intent, overview, route } from './route.mjs'
import { codex } from './codex.mjs'
import { checkFolder, commandFor, defaultProvider, homes, inProject, projectFor, providerLabel, workspace } from './config.mjs'

const providers = {}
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
const expandedFile = join(homedir(), '.agent-remote', 'expanded')
const computer = hostname().split('.')[0]
let available = []
let lastScan = 0
let scanning
let revision = Date.now()
let recentRevision = revision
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
  const results = await Promise.allSettled(Object.values(providers).map(api => api.list()))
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

function wait(res, timeout, ready = () => true) {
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

async function sync({ key, since = 0, force }, response) {
  const [provider, id] = (key || '').split(':')
  const api = providers[provider]
  const external = api?.track && sessions.get(key)?.busy && !turns.get(key)?.local
  const currentVersion = () => key ? revision : recentRevision
  if (!force && since === currentVersion() && Date.now() - lastScan < 18000) {
    await wait(response, external ? 2000 : 20000, () => since !== currentVersion())
  }
  if (response.destroyed) return
  const scanningNow = force || (!key && !since) || Date.now() - lastScan >= 18000
  if (scanningNow) await scan()
  const labels = Object.fromEntries(available.map(id => [id, providerLabel(id)]))
  const result = { computer, available: labels, workspace, defaultProvider }
  if (!key && since !== recentRevision) {
    if (!since) result.expanded = existsSync(expandedFile)
    result.home = projectList(sessions.values(), available)
  }
  if (key) {
    if (!sessions.has(key) && api?.find) {
      const session = await api.find(id)
      if (session) sessions.set(session.key, session)
    }
    if (!sessions.has(key)) {
      if (api && !available.includes(provider)) throw Error('Agent unavailable on host.')
      throw Object.assign(Error('Thread no longer available. Describe the work again.'), { status: 404 })
    }
    let turn = turns.get(key)
    if (!turn || (external && !turn.local)) {
      const latest = await api.read(id)
      if (latest && turns.get(key) === turn) {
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
    if (turn && (external || since !== revision)) result.turn = snapshot(turn)
    result.session = sessions.get(key)
  }
  result.version = currentVersion()
  return result
}

async function attention(key, response) {
  const current = turns.get(key)
  if (current?.busy && !current.approvals?.length) {
    await wait(response, current.local ? 25000 : 3000,
      () => turns.get(key) !== current || !current.busy || current.approvals?.length)
  }
  if (response.destroyed) return
  const result = await sync({ key }, response)
  const turn = result?.turn
  if (!turn || turn.stopped) return { done: true }
  if (turn.busy && !turn.approval) return {}
  return { done: true, turn }
}

function snapshot(run) {
  const { id, question, steers, answer, busy, stopped, error, approvals } = run
  const prompt = approvals?.[0]
  return { id, question, steers, answer, busy, stopped, error, queued: busy && run.queued, approval: prompt?.text, approvalId: prompt?.id, canStop: !!run.stop && busy }
}

function begin(session, question, request) {
  const { key, cwd } = session
  let part
  const run = {
    id: request, question, steers: [], cwd, busy: true, local: true, approvals: [], answer: '',
    prompt(text) {
      run.question = text
      notify()
    },
    write(item, text, replace) {
      if (!run.busy) return
      if (part !== item || replace) run.answer = ''
      part = item
      run.answer += text
      notify()
    },
    ask(text, reply) {
      run.approvals.push({ id: randomUUID(), text, reply })
      session.waiting = true
      notify(true)
    },
    finish(error = '', stopped = false) {
      if (!run.busy) return
      run.busy = session.busy = session.waiting = false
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
  session.waiting = false
  session.updated = Date.now()
  sessions.set(session.key, session)
  notify(true)
  return run
}

async function send({ action, key, provider, text, request, turn, shared, focus, choice, project }, response) {
  let question = text?.trim()
  if (!question || question.length > 32000) throw Error('Enter a message up to 32,000 characters.')
  const automatic = !key && action === 'send' && project === undefined
  let folder
  if (project !== undefined) {
    if (key || action !== 'send' || choice) throw Error('Choose a project or a thread.')
    await scan()
    if (!available.includes(provider)) throw Error('Agent unavailable on host: ' + provider)
    folder = projectList(sessions.values(), available).projects.find(p => p.id === project)?.id
    if (!folder) throw Error('Project unavailable. Refresh and try again.')
    if (response.destroyed) throw Error('Disconnected before sending.')
  }
  if (automatic) {
    const command = commandFor(question)
    provider = command?.provider || provider || defaultProvider
    question = command?.question ?? question
  } else if (key) provider = key.split(':')[0]
  const api = providers[provider]
  if (!api?.send) throw Error('Agent unavailable on host: ' + provider)
  if (shared && !api.steer) throw Error('Sharing requires Codex.')
  const purpose = !folder && !shared && api.active && action !== 'queue' && intent(question)
  if (purpose === 'overview') return { summary: await overview(api) }
  if (automatic) {
    const instruction = question.replace(/https?:\/\/\S+/gi, ' ').trim()
    folder = projectFor(instruction)
    await scan()
    if (!available.includes(provider)) throw Error('Agent unavailable on host: ' + provider)
    const recent = Array.from(sessions.values()).filter(s => s.key.startsWith(provider + ':') && inProject(s, folder))
    if (choice && choice !== 'new') {
      if (!choice.startsWith(provider + ':')) throw Error('Choose a session from the selected provider.')
      key = choice
    } else if (choice !== 'new' && purpose && recent.some(s => s.key === focus)) key = focus
    else if (purpose === 'progress') {
      const active = await api.active()
      if (!active.length) return { summary: 'No recent request on this device. Codex is idle.' }
      if (active.length > 1) return { choices: active, inspect: true }
      key = active[0].key
    } else if (choice !== 'new') {
      const match = await route(instruction, recent, api, folder)
      if (Array.isArray(match)) {
        for (const s of match) if (!sessions.has(s.key)) sessions.set(s.key, s)
        return { choices: match }
      }
      if (match) {
        key = match.key
        if (!sessions.has(key)) sessions.set(match.key, match)
      }
    }
    if (response.destroyed) throw Error('Disconnected before sending.')
  }
  if (key && (automatic || purpose === 'progress')) {
    const current = await sync({ key }, response)
    if (!current) throw Error('Disconnected before sending.')
    if (purpose === 'progress') return { key, inspect: true, turn: current.turn }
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
  if (action === 'sync') return sync(input, response)
  if (action === 'layout') {
    if (typeof input.expanded !== 'boolean') throw Error('Choose a home layout.')
    if (input.expanded) writeFileSync(expandedFile, '', { mode: 0o600 })
    else rmSync(expandedFile, { force: true })
    return {}
  }
  if (action === 'attention') return attention(key, response)
  if (action === 'send' || action === 'steer' || action === 'queue' || action === 'receipt') {
    if (!/^[a-zA-Z0-9-]{16,64}$/.test(request)) throw Error('Missing message ID.')
    if (!requests.has(request)) {
      if (action === 'receipt') throw Error('Delivery unconfirmed. Your draft is still here.')
      const sent = send(input, response)
      requests.set(request, sent)
      setTimeout(() => requests.delete(request), 600000).unref()
    }
    const sent = await requests.get(request)
    return { session: sessions.get(sent.key), turn: sent.turn, text: sent.text, writerConflict: sent.writerConflict,
      inspect: sent.inspect, summary: sent.summary, choices: sent.choices?.map(({ key, title }) => ({ key, title })) }
  }
  const session = sessions.get(key)
  if (!session) throw Error('Session no longer available.')
  const run = turns.get(key)
  if (action === 'stop' && run?.busy && run.stop && run.id === input.turn) {
    await run.stop()
    if (!run.local) {
      turns.delete(key)
      notify()
    }
  } else if (action === 'approve' && run?.approvals?.length && run.approvals[0].id === input.approvalId) {
    run.approvals.shift().reply(input.allow === true)
    session.waiting = run.approvals.length > 0
    notify(true)
  } else throw Error('This action is no longer available.')
  return {}
}
