import { execFile } from 'node:child_process'
import { EventEmitter } from 'node:events'
import { promisify } from 'node:util'
import WebSocket from 'ws'

const pending = new Map()
const running = new Map()
export const events = new EventEmitter()
let next = 0
let connection

async function connect() {
  const { stdout } = await promisify(execFile)('codex', ['app-server', 'daemon', 'version'], { timeout: 6000 })
  const { socketPath, status } = JSON.parse(stdout)
  if (status !== 'running') throw Error('Start the Codex daemon on your Mac.')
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
    const run = running.get(p?.threadId)
    if (!run && (method === 'turn/started' || method === 'turn/completed')) {
      events.emit('activity', p.threadId, method === 'turn/started' ? p.turn.id : null)
      return
    }
    if (!run || (p.turnId && run.id && p.turnId !== run.id)) return
    if (id != null) {
      const answer = result => ws.send(JSON.stringify({ id, result }))
      if (method === 'item/commandExecution/requestApproval' || method === 'item/fileChange/requestApproval') {
        run.ask(p.command || p.reason || 'Allow file changes in ' + run.cwd + '?',
          allow => answer({ decision: allow ? 'accept' : 'decline' }))
      } else {
        ws.send(JSON.stringify({ id, error: { code: -32601, message: 'Unsupported request in Agent Remote' } }))
      }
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
  return {
    key: 'codex:' + t.id, title: t.name || t.preview || 'Untitled thread', cwd: t.cwd,
    updated: t.updatedAt * 1000, busy: t.status.type === 'active'
  }
}

export async function list(limit) {
  const { data } = await request('thread/list', { ...history, limit, useStateDbOnly: true })
  return data.filter(interactive).map(session)
}

export async function search(searchTerm) {
  const { data } = await request('thread/search', { ...history, searchTerm, limit: 30 })
  return data.map(item => item.thread).filter(interactive).map(session)
}

export async function read(threadId) {
  const { data } = await request('thread/turns/list', { threadId, limit: 1, itemsView: 'full', sortDirection: 'desc' })
  const t = data[0]
  if (!t) return null
  const messages = t.items.filter(i => i.type === 'userMessage')
  const steers = messages.map(item => item.content.map(i => i.text || '[Attachment]').join(' '))
  const question = messages[0]?.clientId?.startsWith('remote-steer-') ? null : steers.shift()
  const assistant = t.items.findLast(item => item.type === 'agentMessage')
  return { id: t.id, question: question || '', steers,
    answer: assistant?.text || '', busy: t.status === 'inProgress', error: t.error?.message || '',
    stopped: t.status === 'interrupted', stop: () => interrupt(threadId, t.id) }
}

function interrupt(threadId, turnId) {
  return request('turn/interrupt', { threadId, turnId })
}

export async function steer(threadId, expectedTurnId, text, requestId) {
  await request('turn/steer', { threadId, expectedTurnId, clientUserMessageId: 'remote-steer-' + requestId,
    input: [{ type: 'text', text, text_elements: [] }] })
}

export async function goal(threadId) {
  return (await request('thread/goal/get', { threadId })).goal
}

export async function changeGoal(threadId, { action, text, expectedGoal }) {
  const current = await goal(threadId)
  if (!current || current.createdAt !== expectedGoal?.createdAt || current.status !== expectedGoal.status ||
      current.objective !== expectedGoal.objective) throw Error('The goal changed. Review it and try again.')
  const params = { threadId, origin: 'user' }
  if (action === 'clearGoal') {
    await request('thread/goal/clear', params)
    return null
  }
  if (action === 'editGoal' && text?.trim() && current.status !== 'complete') params.objective = text.trim()
  else if (action === 'pauseGoal' && current.status === 'active') params.status = 'paused'
  else if (action === 'resumeGoal' && ['paused', 'blocked', 'usageLimited', 'budgetLimited'].includes(current.status)) {
    await request('thread/resume', { threadId, excludeTurns: true })
    params.status = 'active'
  } else throw Error('This goal action is no longer available.')
  return (await request('thread/goal/set', params)).goal
}

export async function create(cwd) {
  const { thread } = await request('thread/start', { cwd, ephemeral: false })
  return thread.id
}

export function track(threadId, run, turnId) {
  run.id = turnId
  run.stop = () => interrupt(threadId, turnId)
  running.set(threadId, run)
}

export async function resume(threadId) {
  try {
    const { thread } = await request('thread/resume', { threadId, excludeTurns: true })
    if (thread.status.type === 'active') throw Error('This session is working in another window.')
    return true
  } catch (error) {
    if (error.code === -32600 && error.message.includes('already has an active writer')) return false
    throw error
  }
}

export async function send(threadId, run) {
  running.set(threadId, run)
  try {
    const { turn } = await request('turn/start', { threadId, input: [{ type: 'text', text: run.question, text_elements: [] }] })
    if (run.busy) track(threadId, run, turn.id)
  } catch (e) {
    running.delete(threadId)
    throw e
  }
}

export async function dictate(bytes, mime) {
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
