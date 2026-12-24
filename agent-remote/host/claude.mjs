import { spawn, execFile } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { createInterface } from 'node:readline'
import { promisify } from 'node:util'
import { fileURLToPath } from 'node:url'
import { history } from './claude-history.mjs'

const runFile = promisify(execFile)
const reader = fileURLToPath(new URL('./claude-history.mjs', import.meta.url))

export function claude(name, home) {
  const env = home ? { ...process.env, CLAUDE_CONFIG_DIR: home } : process.env

  async function sessions(id) {
    if (!home) return history(id)
    const { stdout } = await runFile(process.execPath, id ? [reader, id] : [reader], {
      env, timeout: 15000, maxBuffer: 16 * 1024 * 1024
    })
    return JSON.parse(stdout)
  }

  async function list() {
    return (await sessions()).map(({ id, ...session }) => ({ key: name + ':' + id, ...session }))
  }

  return { list, read: sessions, create: () => randomUUID(), send: (id, run, { fresh }) => send(id, run, fresh, env) }
}

async function active(env) {
  const { stdout } = await runFile('claude', ['agents', '--json'], { env, timeout: 8000 })
  return new Set(JSON.parse(stdout).map(s => s.sessionId ?? s.id))
}

async function send(id, run, fresh, env) {
  if (!fresh && (await active(env)).has(id)) throw Error('This session is in use. Close it in Claude before resuming.')
  const child = spawn('claude', ['-p', fresh ? '--session-id' : '--resume', id,
    '--output-format', 'stream-json', '--verbose', '--include-partial-messages'], {
    env, cwd: run.cwd, stdio: ['pipe', 'pipe', 'ignore']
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
