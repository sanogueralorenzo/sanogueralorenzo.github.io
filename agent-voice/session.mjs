import { spawn } from 'node:child_process'
import { mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { createInterface } from 'node:readline'

export function startSession(offer, answer, closeAudio) {
  const cwd = mkdtempSync(join(tmpdir(), 'agent-voice-'))
  const env = {}
  for (const key of ['HOME', 'USER', 'TMPDIR', 'LANG', 'CODEX_HOME', 'LOGNAME', 'PATH']) {
    if (process.env[key]) env[key] = process.env[key]
  }
  const server = spawn('codex', ['app-server', '--stdio', '--log-dir', cwd], {
    cwd, env, stdio: ['pipe', 'pipe', 'ignore']
  })
  let threadId
  let stopped = false

  function send(method, params) {
    server.stdin.write(JSON.stringify({ id: method, method, params }) + '\n')
  }

  function stop() {
    if (stopped) return
    stopped = true
    closeAudio()
    if (threadId && server.stdin.writable) {
      send('thread/realtime/stop', { threadId })
    } else {
      server.stdin.end()
    }
    setTimeout(() => server.kill('SIGKILL'), 2000).unref()
  }

  process.once('SIGTERM', stop)
  process.once('SIGINT', stop)
  server.on('error', stop)
  server.stdin.on('error', stop)
  server.once('close', () => {
    stop()
    rmSync(cwd, { recursive: true, force: true })
    process.exit()
  })

  createInterface({ input: server.stdout }).on('line', line => {
    let message
    try {
      message = JSON.parse(line)
    } catch {
      return stop()
    }
    const { id, method, params, result, error } = message
    if (stopped) {
      if (id === 'thread/realtime/stop' || method === 'thread/realtime/closed') server.stdin.end()
      return
    }
    if (error) return stop()
    switch (method ?? id) {
      case 'initialize':
        server.stdin.write('{"method":"initialized"}\n')
        send('account/read', { refreshToken: false })
        break
      case 'account/read':
        if (result?.account?.type !== 'chatgpt') return stop()
        send('thread/start', {
          cwd, runtimeWorkspaceRoots: [cwd], ephemeral: true,
          sandbox: 'read-only', approvalPolicy: 'never', environments: [],
          baseInstructions: 'Only participate in the voice conversation. Do not use tools.'
        })
        break
      case 'thread/start':
        if (!result?.thread?.ephemeral || !result.thread.id) return stop()
        threadId = result.thread.id
        send('thread/realtime/start', {
          threadId, version: 'v3', outputModality: 'audio', includeStartupContext: false,
          transport: { type: 'webrtc', sdp: offer },
          prompt: "Have a natural voice conversation. Wait for the user to speak. Answer directly and concisely in the user's language. Do not use tools."
        })
        break
      case 'thread/realtime/sdp':
        Promise.resolve(answer(params.sdp)).catch(stop)
        break
      case 'thread/realtime/error':
      case 'thread/realtime/closed':
        stop()
    }
  })
  send('initialize', {
    clientInfo: { name: 'agent_voice', title: 'Agent Voice', version: '1.0.0' },
    capabilities: { experimentalApi: true }
  })
  return stop
}
