import { execFile } from 'node:child_process'
import { EventEmitter } from 'node:events'
import { promisify } from 'node:util'
import { watch } from 'node:fs'
import { readFile } from 'node:fs/promises'
import { homedir } from 'node:os'
import { join } from 'node:path'
import WebSocket from 'ws'
import { goalChange } from './codex/goals.mjs'
import { codexQueue, messageText, userInput } from './codex/messages.mjs'

export function codex(name, home) {
  const pending = new Map()
  const running = new Map()
  const events = new EventEmitter()
  let next = 0
  let connection

  async function daemonSocket() {
    const env = home ? { ...process.env, CODEX_HOME: home } : process.env
    const { stdout } = await promisify(execFile)('codex', ['app-server', 'daemon', 'version'], { timeout: 6000, env })
    const { socketPath, status } = JSON.parse(stdout)
    if (status !== 'running') throw Error('Start the Codex daemon on your Mac.')
    return socketPath
  }

  async function connect() {
    const socketPath = process.env.AGENT_REMOTE_CODEX_SOCKET || await daemonSocket()
    const ws = new WebSocket('ws+unix://' + socketPath + ':/', { handshakeTimeout: 5000 })
    await new Promise((resolve, reject) => {
      ws.once('open', resolve)
      ws.once('error', reject)
    })
    ws.on('error', () => ws.terminate())
    ws.on('close', () => {
      connection = null
      for (const { reject } of pending.values()) reject(Error('Codex disconnected.'))
      pending.clear()
      for (const run of running.values()) run.lost()
      running.clear()
    })
    ws.on('message', raw => receive(ws, JSON.parse(raw)))
    await rpc(ws, 'initialize', { clientInfo: { name: 'agent_remote', title: 'Agent Remote', version: '1.0' }, capabilities: { experimentalApi: true } })
      .catch(e => { ws.terminate(); throw e })
    ws.send(JSON.stringify({ method: 'initialized' }))
    return ws
  }

  function receive(ws, { id, method, params, error, result }) {
    if (!method) {
      const call = pending.get(id)
      if (!call) return
      pending.delete(id)
      if (error) call.reject(Object.assign(Error(error.message), { code: error.code }))
      else call.resolve(result)
      return
    }
    const threadId = params?.threadId
    if (method === 'thread/goal/updated' || method === 'thread/goal/cleared') {
      events.emit('goal', threadId, params.goal ?? null)
      return
    }
    if (method === 'thread/queue/changed') {
      events.emit('queue', threadId)
      return
    }
    const run = running.get(threadId)
    if (!run) {
      if (method === 'turn/started') events.emit('activity', threadId, params.turn.id)
      if (method === 'turn/completed') events.emit('activity', threadId, null)
      return
    }
    if (method === 'turn/started') track(threadId, run, params.turn.id)
    if (params.turnId && run.id && params.turnId !== run.id) return
    if (id != null) {
      requestApproval(ws, run, id, method, params)
    } else if (method === 'item/started' && params.item.type === 'userMessage' && !run.question) {
      run.prompt(messageText(params.item.content))
    } else if (method === 'item/agentMessage/delta') {
      run.write(params.itemId, params.delta)
    } else if (method === 'item/completed' && params.item.type === 'agentMessage') {
      run.write(params.item.id, params.item.text, true)
    } else if (method === 'turn/completed' && (!run.id || run.id === params.turn.id)) {
      running.delete(threadId)
      run.finish(params.turn.error?.message, params.turn.status === 'interrupted')
    }
  }

  function requestApproval(ws, run, id, method, params) {
    if (method !== 'item/commandExecution/requestApproval' && method !== 'item/fileChange/requestApproval') {
      ws.send(JSON.stringify({ id, error: { code: -32601, message: 'Unsupported request in Agent Remote' } }))
      return
    }
    const prompt = params.command || params.reason || 'Allow file changes in ' + run.cwd + '?'
    run.ask(prompt, allow => {
      const decision = allow ? 'accept' : 'decline'
      ws.send(JSON.stringify({ id, result: { decision } }))
    })
  }

  function rpc(ws, method, params) {
    const id = ++next
    return new Promise((resolve, reject) => {
      const timeout = setTimeout(() => {
        pending.delete(id)
        reject(Error('Codex did not respond. Refresh before retrying.'))
      }, 30000)
      pending.set(id, {
        resolve: value => { clearTimeout(timeout); resolve(value) },
        reject: e => { clearTimeout(timeout); reject(e) }
      })
      ws.send(JSON.stringify({ id, method, params }))
    })
  }

  async function request(method, params) {
    connection ??= connect().catch(e => { connection = null; throw e })
    return rpc(await connection, method, params)
  }

  const history = { sortKey: 'updated_at', currentAccountOnly: true, sourceKinds: ['cli', 'vscode', 'appServer', 'exec'] }

  function interactive(t) {
    return !t.ephemeral && !t.preview?.startsWith('<realtime_delegation>')
  }

  function session(t) {
    const busy = t.status.type === 'active'
    const waiting = busy && t.status.activeFlags.some(flag => flag === 'waitingOnApproval' || flag === 'waitingOnUserInput')
    return {
      key: name + ':' + t.id, title: t.name || t.preview || 'Untitled thread', cwd: t.cwd,
      updated: t.updatedAt * 1000, busy, waiting
    }
  }

  function watchTurn(id, changed) {
    try {
      const watcher = watch(join(home || join(homedir(), '.codex'), 'sessions'), { recursive: true }, (_, file) => {
        if (file?.endsWith(id + '.jsonl')) changed()
      })
      watcher.on('error', () => watcher.close())
      return watcher
    } catch (error) {
      if (error.code !== 'ENOENT') console.error('Turn watch unavailable:', error.code)
    }
  }

  async function pins() {
    try {
      const file = join(home || join(homedir(), '.codex'), '.codex-global-state.json')
      return new Set(JSON.parse(await readFile(file, 'utf8'))['pinned-thread-ids'])
    } catch {
      return new Set()
    }
  }

  async function list() {
    const pinned = await pins()
    const sessions = []
    let cursor
    do {
      const page = await request('thread/list', { ...history, limit: 100, useStateDbOnly: true, cursor })
      for (const thread of page.data) {
        if (interactive(thread)) sessions.push({ ...session(thread), pinned: pinned.has(thread.id) })
      }
      cursor = page.nextCursor
    } while (cursor)
    return sessions
  }

  async function find(id) {
    const { data } = await request('thread/list', { ...history, limit: 1, includedThreadIds: [id] })
    if (data[0] && interactive(data[0])) return session(data[0])
  }

  async function read(threadId) {
    const { data } = await request('thread/turns/list', { threadId, limit: 1, itemsView: 'full', sortDirection: 'desc' })
    const t = data[0]
    if (!t) return null
    const messages = t.items.filter(i => i.type === 'userMessage')
    const [question = '', ...steers] = messages.map(item => messageText(item.content))
    const assistant = t.items.findLast(item => item.type === 'agentMessage')
    return { id: t.id, question, steers,
      answer: assistant?.text || '', busy: t.status === 'inProgress', error: t.error?.message || '',
      stopped: t.status === 'interrupted', stop: () => interrupt(threadId, t.id) }
  }

  function interrupt(threadId, turnId) {
    return request('turn/interrupt', { threadId, turnId })
  }

  async function goal(threadId) {
    return (await request('thread/goal/get', { threadId })).goal
  }

  async function changeGoal(threadId, command) {
    const change = goalChange(await goal(threadId), command)
    const params = { threadId, origin: 'user' }
    if (change === null) {
      await request('thread/goal/clear', params)
      return null
    }
    return (await request('thread/goal/set', { ...params, ...change })).goal
  }

  async function create(cwd) {
    const { thread } = await request('thread/start', { cwd, ephemeral: false })
    return thread.id
  }

  function track(threadId, run, turnId) {
    run.id = turnId
    run.stop = () => interrupt(threadId, turnId)
    running.set(threadId, run)
  }

  async function resume(threadId) {
    try {
      const { thread } = await request('thread/resume', { threadId, excludeTurns: true })
      if (thread.status.type === 'active') throw Error('This session is working in another window.')
      return true
    } catch (error) {
      if (error.code === -32600 && error.message.includes('already has an active writer')) return false
      throw error
    }
  }

  async function send(threadId, run, { image, goal }) {
    running.set(threadId, run)
    try {
      if (goal) return await changeGoal(threadId, goal)
      const { turn } = await request('turn/start', { threadId, clientUserMessageId: 'remote-' + run.id, input: userInput(run.question, image) })
      if (run.busy) track(threadId, run, turn.id)
    } catch (e) {
      running.delete(threadId)
      throw e
    }
  }

  async function dictate(bytes, mime) {
    const type = { 'audio/mp4': 'm4a', 'audio/webm': 'webm', 'audio/wav': 'wav', 'audio/ogg': 'ogg' }[mime]
    if (!type || !bytes.length) throw Error('No supported recording received.')
    const form = new FormData()
    form.append('file', new Blob([bytes], { type: mime }), 'audio.' + type)
    for (const refreshToken of [false, true]) {
      const auth = await request('getAuthStatus', { includeToken: true, refreshToken })
      if (auth.authMethod !== 'chatgpt' || !auth.authToken) throw Error('Sign into Codex with ChatGPT on the host.')
      const response = await fetch('https://chatgpt.com/backend-api/transcribe', {
        method: 'POST', body: form, signal: AbortSignal.timeout(45000), redirect: 'error',
        headers: { Authorization: 'Bearer ' + auth.authToken }
      })
      if (response.status === 401) continue
      if (!response.ok) throw Error('Dictation failed (' + response.status + ').')
      const text = (await response.json()).text?.trim()
      if (!text) throw Error('No speech detected. Try recording again.')
      return text
    }
    throw Error('Sign into Codex again on the host.')
  }

  return { events, list, find, read, watchTurn, goal, changeGoal, create, track, resume, send, dictate, ...codexQueue(request) }
}
