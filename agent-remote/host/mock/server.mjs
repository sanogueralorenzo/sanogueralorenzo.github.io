import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { createServer } from 'node:http'
import { createServer as https } from 'node:https'
import { join } from 'node:path'
import { setTimeout as sleep } from 'node:timers/promises'
import { response } from './model.mjs'

const home = mkdtempSync('/tmp/agent-remote-')
const directory = join(home, '.codex')
const socket = join(home, 'app.sock')
const workspace = join(home, 'workspace')
let child
let closing = false
async function close(code) {
  if (closing) return
  closing = true
  if (child?.pid && child.exitCode == null && child.signalCode == null) {
    child.kill()
    const timeout = setTimeout(() => child.kill('SIGKILL'), 3000)
    await once(child, 'exit')
    clearTimeout(timeout)
  }
  process.exit(code)
}
process.on('exit', () => {
  if (!closing) child?.kill()
  rmSync(home, { recursive: true, force: true })
})
for (const signal of ['SIGINT', 'SIGTERM', 'SIGHUP']) process.on(signal, () => close(0))

process.env.HOME = home
process.env.CODEX_HOME = directory
process.env.AGENT_REMOTE_CWD = workspace
process.env.AGENT_REMOTE_CODEX_SOCKET = socket
mkdirSync(workspace)
mkdirSync(join(directory, 'rules'), { recursive: true })
const { serve } = await import('../server.mjs')
const { invite } = await import('../access.mjs')
const panel = readFileSync(new URL('index.html', import.meta.url))
const web = new URL('../../shared/build/dist/wasmJs/productionExecutable/index.html', import.meta.url)
const requests = new Map()
const panels = new Set()
const clients = new Set()
const history = []
let nativeLink

function update(event) {
  if (event) {
    history.unshift(new Date().toTimeString().slice(0, 8) + '  ' + event)
    history.length = Math.min(history.length, 12)
  }
  const data = JSON.stringify({ requests: Array.from(requests.values(), r => r.state), history,
    connections: clients.size, native: !!nativeLink })
  for (const res of panels) res.write('data: ' + data + '\n\n')
}

function app(req, res) {
  const path = req.url.split('?')[0]
  if (path === '/dictate') {
    req.resume()
    res.writeHead(503, { 'Content-Type': 'application/json' })
    return res.end(JSON.stringify({ error: 'Dictation is offline in the mock host.' }))
  }
  if (path === '/api' && req.method === 'POST') {
    const timer = setTimeout(() => {
      clients.add(res)
      update('Client connected')
    }, 150)
    res.once('close', () => {
      clearTimeout(timer)
      if (clients.delete(res)) update('Client disconnected')
    })
  }
  return serve(req, res)
}

async function body(req, limit) {
  let text = ''
  req.setEncoding('utf8')
  for await (const part of req) {
    text += part
    if (text.length > limit) throw Error('Request too large.')
  }
  return JSON.parse(text)
}

const server = createServer(async (req, res) => {
  const path = req.url
  const origin = req.headers.origin
  res.setHeader('Cache-Control', 'no-store')
  res.setHeader('X-Frame-Options', 'DENY')
  if (req.headers.host !== address || (origin && origin !== 'http://' + address)) return res.writeHead(403).end()
  try {
    if (path === '/v1/responses' && req.method === 'POST' && !origin) {
      const { input } = await body(req, 32 * 1024 * 1024)
      const pending = response(res, input, update)
      const { id } = pending.state
      requests.set(id, pending)
      res.once('close', () => {
        requests.delete(id)
        update(res.writableEnded ? 'Response closed' : 'Model request cancelled')
      })
      return update('Model request received')
    }
    if (req.method === 'GET' && path === '/mock') {
      return res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }).end(panel)
    }
    if (req.method === 'GET' && path === '/mock/events') {
      res.writeHead(200, { 'Content-Type': 'text/event-stream' })
      panels.add(res)
      res.once('close', () => panels.delete(res))
      return update()
    }
    if (req.method === 'POST' && path === '/mock' && req.headers['content-type'] === 'application/json') {
      const command = await body(req, 32000)
      if (command.action === 'pair') {
        if (command.native && !nativeLink) throw Error('Start the mock with --tailscale for a device link.')
        if (!command.native && !existsSync(web)) throw Error('Build the web client with ./gradlew :shared:wasmJsBrowserDistribution')
        const link = command.native ? nativeLink() : 'http://' + address + '/#' + invite()
        return res.end(link)
      }
      if (command.action === 'disconnect') {
        for (const stream of clients) if (stream.headersSent) stream.destroy()
      } else {
        const pending = requests.get(command.id)
        if (!pending) throw Error('This request has ended.')
        pending.control(command)
      }
      update(command.action)
      return res.end()
    }
    return app(req, res)
  } catch (error) {
    if (res.headersSent) return res.destroy()
    res.writeHead(400).end(error.message)
  }
})
server.listen(0, '127.0.0.1')
await once(server, 'listening')
const address = '127.0.0.1:' + server.address().port
writeFileSync(join(directory, 'config.toml'), `model = "gpt-5"
model_provider = "mock"
sandbox_mode = "read-only"
approval_policy = "on-request"

[model_providers.mock]
name = "Local mock"
base_url = "http://${address}/v1"
wire_api = "responses"
request_max_retries = 0
stream_max_retries = 0
stream_idle_timeout_ms = 3600000
`)
writeFileSync(join(directory, 'rules', 'mock.rules'), 'prefix_rule(pattern=["node", "--version"], decision="prompt")\n')
child = spawn('codex', ['app-server', '--listen', 'unix://' + socket], {
  cwd: workspace, env: { HOME: home, CODEX_HOME: directory, PATH: process.env.PATH, SHELL: '/bin/sh' },
  stdio: ['ignore', 'ignore', 'inherit']
})
child.once('exit', () => {
  if (!closing) {
    console.error('Isolated Codex stopped.')
    close(1)
  }
})
for (let i = 0; i < 200 && !existsSync(socket); i++) await sleep(50)
if (!existsSync(socket)) throw Error('Isolated Codex did not start.')

if (process.argv.includes('--tailscale')) {
  const { tailnet } = await import('../tailnet.mjs')
  const { ip, tls, pin } = await tailnet()
  const remote = https(tls(), app).listen(0, ip)
  await once(remote, 'listening')
  nativeLink = () => 'https://' + ip + ':' + remote.address().port + '/#' + invite() + '.' + pin
}
console.log('Mock model controls at http://' + address + '/mock')
console.log('Workspace: ' + workspace + ' · Ctrl+C to remove')
