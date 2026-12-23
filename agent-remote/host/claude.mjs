import { getSessionMessages, listSessions, renameSession } from '@anthropic-ai/claude-agent-sdk'
import { spawn, execFile } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { createInterface } from 'node:readline'
import { promisify } from 'node:util'

async function active() {
  const { stdout } = await promisify(execFile)('claude', ['agents', '--json'], { timeout: 8000 })
  return new Set(JSON.parse(stdout).map(s => s.sessionId ?? s.id))
}

export async function list(limit) {
  const [sessions, busy] = await Promise.all([listSessions({ limit }), active()])
  return sessions.filter(s => s.cwd && !s.archived).map(s => ({
    key: 'claude:' + s.sessionId, title: s.customTitle || s.summary || s.firstPrompt || 'Untitled session',
    updated: s.lastModified, cwd: s.cwd, busy: busy.has(s.sessionId)
  }))
}

function text(message) {
  const content = message?.message?.content
  return typeof content === 'string' ? content : content?.filter(i => i.type === 'text').map(i => i.text).join('\n') || ''
}

export async function read(id) {
  const messages = await getSessionMessages(id)
  const index = messages.findLastIndex(m => m.type === 'user' && text(m))
  if (index < 0) return null
  const reply = messages.slice(index + 1).findLast(m => m.type === 'assistant' && text(m))
  return { id: messages[index].uuid, question: text(messages[index]), answer: text(reply) }
}

export const create = () => randomUUID()
export const rename = (id, title) => renameSession(id, title)

export async function send(id, run, fresh) {
  if (!fresh && (await active()).has(id)) throw Error('This session is in use. Close it in Claude before resuming.')
  const child = spawn('claude', ['-p', fresh ? '--session-id' : '--resume', id,
    '--output-format', 'stream-json', '--verbose', '--include-partial-messages'], {
    cwd: run.cwd, stdio: ['pipe', 'pipe', 'ignore']
  })
  let stopped = false
  run.stop = () => {
    stopped = true
    child.kill('SIGINT')
    setTimeout(() => { if (child.exitCode == null) child.kill('SIGTERM') }, 4000).unref()
  }
  child.on('error', () => run.finish('Could not start Claude. Check the CLI and working directory.'))
  child.stdin.on('error', () => {})
  let part = 0
  createInterface({ input: child.stdout }).on('line', line => {
    let entry
    try { entry = JSON.parse(line) } catch { return }
    if (entry.type === 'stream_event') {
      if (entry.event.type === 'message_start') part++
      if (entry.event.delta?.type === 'text_delta') run.write(part, entry.event.delta.text)
    }
    if (entry.type === 'result') {
      if (!entry.is_error && entry.result) run.write(part, entry.result, true)
      run.finish(entry.is_error ? entry.result || 'Claude could not finish.' : '', stopped)
    }
  })
  child.on('close', () => run.finish(stopped ? '' : 'Claude disconnected. Check the host login.', stopped))
  child.stdin.end(run.question)
}
