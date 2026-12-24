import { execFile } from 'node:child_process'
import { EventEmitter } from 'node:events'
import { promisify } from 'node:util'
import { watch } from 'node:fs'
import { readFile } from 'node:fs/promises'
import { homedir } from 'node:os'
import { join } from 'node:path'
import WebSocket from 'ws'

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
    ws.on('message', raw => {
      const { id, method, params: p, error, result } = JSON.parse(raw)
      if (!method) {
        const call = pending.get(id)
        if (call) {
          pending.delete(id)
          if (error) call.reject(Object.assign(Error(error.message), { code: error.code }))
          else call.resolve(result)
        }
        return
      }
      if (method === 'thread/goal/updated' || method === 'thread/goal/cleared') {
        events.emit('goal', p.threadId, p.goal ?? null)
        return
      }
      if (method === 'thread/queue/changed') {
        events.emit('queue', p.threadId)
        return
      }
      const run = running.get(p?.threadId)
      if (!run && (method === 'turn/started' || method === 'turn/completed')) {
        events.emit('activity', p.threadId, method === 'turn/started' ? p.turn.id : null)
        return
      }
      if (run && method === 'turn/started') track(p.threadId, run, p.turn.id)
      if (!run || (p.turnId && run.id && p.turnId !== run.id)) return
      if (id != null) {
        const answer = result => ws.send(JSON.stringify({ id, result }))
        if (method === 'item/commandExecution/requestApproval' || method === 'item/fileChange/requestApproval') {
          run.ask(p.command || p.reason || 'Allow file changes in ' + run.cwd + '?',
            allow => answer({ decision: allow ? 'accept' : 'decline' }))
        } else {
          ws.send(JSON.stringify({ id, error: { code: -32601, message: 'Unsupported request in Agent Remote' } }))
        }
      } else if (method === 'item/started' && p.item.type === 'userMessage' && !run.question) {
        run.prompt(messageText(p.item))
      } else if (method === 'item/agentMessage/delta') {
        run.write(p.itemId, p.delta)
      } else if (method === 'item/completed' && p.item.type === 'agentMessage') {
        run.write(p.item.id, p.item.text, true)
      } else if (method === 'turn/completed' && (!run.id || run.id === p.turn.id)) {
        running.delete(p.threadId)
        run.finish(p.turn.error?.message, p.turn.status === 'interrupted')
      }
    })
    await rpc(ws, 'initialize', { clientInfo: { name: 'agent_remote', title: 'Agent Remote', version: '1.0' }, capabilities: { experimentalApi: true } })
      .catch(e => { ws.terminate(); throw e })
    ws.send(JSON.stringify({ method: 'initialized' }))
    return ws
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

  async function active() {
    const { data: ids } = await request('thread/loaded/list', {})
    const tasks = []
    for (let i = 0; i < ids.length; i += 100) {
      const { data } = await request('thread/list', { ...history, limit: 100, includedThreadIds: ids.slice(i, i + 100) })
      for (const thread of data) {
        if (!interactive(thread) || thread.status.type !== 'active') continue
        tasks.push(session(thread))
      }
    }
    return tasks
  }

  async function find(id) {
    const { data } = await request('thread/list', { ...history, limit: 1, includedThreadIds: [id] })
    if (data[0] && interactive(data[0])) return session(data[0])
  }

  async function search(searchTerm) {
    const { data } = await request('thread/search', { ...history, searchTerm, limit: 30 })
    return data.map(item => item.thread).filter(interactive).map(session)
  }

  function messageText(item) {
    return item.content.map(i => i.text).filter(Boolean).join(' ') || '[Attachment]'
  }

  async function read(threadId) {
    const { data } = await request('thread/turns/list', { threadId, limit: 1, itemsView: 'full', sortDirection: 'desc' })
    const t = data[0]
    if (!t) return null
    const messages = t.items.filter(i => i.type === 'userMessage')
    const steers = messages.map(messageText)
    const question = steers.shift()
    const assistant = t.items.findLast(item => item.type === 'agentMessage')
    return { id: t.id, question: question || '', steers,
      answer: assistant?.text || '', busy: t.status === 'inProgress', error: t.error?.message || '',
      stopped: t.status === 'interrupted', stop: () => interrupt(threadId, t.id) }
  }

  function interrupt(threadId, turnId) {
    return request('turn/interrupt', { threadId, turnId })
  }

  function input(text, image) {
    const parts = [{ type: 'text', text, text_elements: [] }]
    if (image) parts.push({ type: 'image', url: image })
    return parts
  }

  async function queue(threadId, text, requestId, image) {
    await request('thread/queue/add', { threadId, clientUserMessageId: 'remote-queue-' + requestId,
      input: input(text, image) })
  }

  async function* submissions(threadId) {
    let cursor
    do {
      const page = await request('thread/queue/list', { threadId, cursor })
      yield* page.data
      cursor = page.nextCursor
    } while (cursor)
  }

  function queuedMessage(item) {
    const parts = item.input.filter(part => part.type === 'text')
    const editable = parts.length === 1 && !parts[0].text_elements?.length
    const text = messageText({ content: item.input }).split('\nShared file: ')[0]
    return { id: item.id, text, editable }
  }

  async function queued(threadId) {
    const messages = []
    for await (const item of submissions(threadId)) messages.push(queuedMessage(item))
    return messages
  }

  async function changeQueue(threadId, { action, queuedId, turn, text, expectedText }) {
    for await (const item of submissions(threadId)) {
      if (item.id !== queuedId) continue
      const message = queuedMessage(item)
      if (message.text !== expectedText) throw Error('That queued message changed. Review it and try again.')
      const params = { threadId, queuedSubmissionId: queuedId }
      if (action === 'editQueued') {
        if (!message.editable || !text?.trim() || text.length > 32000) throw Error('Cannot save this message.')
        const part = item.input.find(part => part.type === 'text')
        part.text = text.trim() + part.text.slice(message.text.length)
        await request('thread/queue/update', { ...params, input: item.input })
        return
      }
      const { deleted } = await request('thread/queue/delete', params)
      if (!deleted) break
      if (action === 'removeQueued') return
      const submission = { threadId, input: item.input, clientUserMessageId: item.clientUserMessageId,
        responsesapiClientMetadata: item.responsesapiClientMetadata }
      try {
        await request('turn/steer', { ...submission, expectedTurnId: turn })
      } catch (error) {
        if (error.code == null) throw Error('Could not confirm steering. Check the conversation before retrying.')
        await request('thread/queue/add', submission)
          .catch(() => { throw Error('Could not steer or restore the queued message. Check the conversation.') })
        throw Error('Could not steer. The message was returned to the queue.')
      }
      return message.text
    }
    throw Error('That message is no longer queued.')
  }

  async function goal(threadId) {
    return (await request('thread/goal/get', { threadId })).goal
  }

  async function changeGoal(threadId, { action, text, expectedGoal }) {
    const current = await goal(threadId)
    const params = { threadId, origin: 'user' }
    if (action === 'startGoal') {
      if (current && current.status !== 'complete') throw Error('This thread already has a goal.')
      params.status = 'active'
    } else {
      if (!current || current.createdAt !== expectedGoal?.createdAt || current.status !== expectedGoal.status ||
          current.objective !== expectedGoal.objective) throw Error('The goal changed. Review it and try again.')
      if (action === 'clearGoal') {
        await request('thread/goal/clear', params)
        return null
      }
      if (action === 'pauseGoal' && current.status === 'active') params.status = 'paused'
      else if (action === 'resumeGoal' && ['paused', 'blocked', 'usageLimited', 'budgetLimited'].includes(current.status)) {
        params.status = 'active'
      } else if (action !== 'editGoal' || current.status === 'complete') throw Error('This goal action is unavailable.')
    }
    if (action === 'startGoal' || action === 'editGoal') {
      if (!text?.trim() || text.length > 32000) throw Error('Enter a goal up to 32,000 characters.')
      params.objective = text.trim()
    }
    return (await request('thread/goal/set', params)).goal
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

  async function send(threadId, run, fresh, image) {
    running.set(threadId, run)
    try {
      const { turn } = await request('turn/start', { threadId, clientUserMessageId: 'remote-' + run.id, input: input(run.question, image) })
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

  return { events, list, active, find, search, read, watchTurn, goal, changeGoal, queue, queued, changeQueue, create, track, resume, send, dictate }
}
