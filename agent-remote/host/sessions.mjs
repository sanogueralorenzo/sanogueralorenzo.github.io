import { randomUUID } from 'node:crypto'
import { homedir, hostname } from 'node:os'
import { join } from 'node:path'
import { attach } from './sharing.mjs'
import { intent, overview, route } from './route.mjs'
import { codex } from './codex.mjs'
import { checkFolder, commandFor, defaultProvider, inProject, projectFor, workspace } from './config.mjs'

const work = process.argv.includes('--codex-work')
const providers = { codex: codex('codex', work ? join(homedir(), '.codex') : process.env.CODEX_HOME) }
if (work) providers['codex-work'] = codex('codex-work', join(homedir(), '.codex-work'))
export const dictate = providers.codex.dictate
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
    session.busy = false
    session.updated = Date.now()
    notify()
  })
}

function notify() {
  revision++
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
  if (changed || reading || previous.join() !== available.join()) notify()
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
      waiting.delete(wake)
      res.off('close', finish)
      resolve()
    }
    const timer = setTimeout(finish, timeout)
    waiting.add(wake)
    res.on('close', finish)
  })
}

async function sync({ key, since = 0, force }, response) {
  const [provider, id] = (key || '').split(':')
  const api = providers[provider]
  const external = api?.track && sessions.get(key)?.busy && !turns.get(key)?.local
  if (!force && since === revision && Date.now() - lastScan < 18000) await wait(response, external ? 2000 : 20000)
  if (response.destroyed) return
  const scanningNow = force || (!key && !since) || Date.now() - lastScan >= 18000
  if (scanningNow) await scan()
  const result = { computer, available, workspace, defaultProvider }
  if (!key && !since) {
    result.recent = [...sessions.values()]
      .filter(s => available.includes(s.key.split(':')[0]))
      .sort((a, b) => b.updated - a.updated || b.key.localeCompare(a.key))
      .map(({ key, title }) => ({ key, title }))
  }
  if (key) {
    if (!sessions.has(key) && api?.find) {
      const session = await api.find(id)
      if (session) update(session)
    }
    if (!sessions.has(key)) throw Error('Thread no longer available. Describe the work again.')
    let turn = turns.get(key)
    if (!turn || (external && !turn.local)) {
      const latest = await api.read(id)
      if (latest && turns.get(key) === turn) {
        turns.set(key, latest)
        const session = sessions.get(key)
        if (api.track && session && session.busy !== latest.busy) {
          session.busy = latest.busy
          notify()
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
  result.version = revision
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
      notify()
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
  notify()
  return run
}

async function send({ action, key, provider, text, request, turn, shared, focus, choice }, response) {
  let question = text?.trim()
  if (!question || question.length > 32000) throw Error('Enter a message up to 32,000 characters.')
  const automatic = !key && action === 'send'
  if (automatic) {
    const command = commandFor(question)
    provider = command?.provider || provider || defaultProvider
    question = command?.question ?? question
  } else if (key) provider = key.split(':')[0]
  const api = providers[provider]
  if (!api?.send) throw Error('Provider unavailable on host.')
  const purpose = !shared && api.active && action !== 'queue' && intent(question)
  if (purpose === 'overview') return { summary: await overview(api) }
  const folder = automatic ? projectFor(question) : undefined
  if (automatic) {
    await scan()
    if (!available.includes(provider)) throw Error('Provider unavailable on host.')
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
      const match = await route(question, recent, api, folder)
      if (Array.isArray(match)) {
        for (const s of match) if (!sessions.has(s.key)) update(s)
        return { choices: match }
      }
      if (match) {
        key = match.key
        if (!sessions.has(key)) update(match)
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
  if (shared && !api.steer) throw Error('Sharing requires Codex.')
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
  if (action === 'attention') return attention(key, response)
  if (action === 'send' || action === 'steer' || action === 'queue') {
    if (!/^[a-zA-Z0-9-]{16,64}$/.test(request)) throw Error('Missing message ID.')
    if (!requests.has(request)) {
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
    notify()
  } else throw Error('This action is no longer available.')
  return {}
}
