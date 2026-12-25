import { randomUUID } from 'node:crypto'
import { call } from '../src/local.ts'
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
  let sequence = 0

  function send(method, params) {
    server.stdin.write(JSON.stringify({ id: method.endsWith("appendSpeech") ? ++sequence : method, method, params }) + '\n')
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
          threadId, version: 'v3', clientManagedHandoffs: true, outputModality: 'audio', includeStartupContext: false,
          transport: { type: 'webrtc', sdp: offer },
          prompt: "You are the audio interface for Agent. Listen for speech. Agent handles all requests and supplies the spoken responses. Do not answer independently or use tools."
        })
        break
      case 'thread/realtime/transcript/done':
        if (params.threadId !== threadId || params.role !== 'user' || !params.text?.trim()) break
        call({ action: 'send', request: randomUUID(), text: params.text, voice: true })
          .then(result => {
            if (!stopped) send('thread/realtime/appendSpeech', {
              threadId, text: result.outcome === 'finished' ? result.preview.slice(0, 2000) : 'I could not finish that request. Check Agent.'
            })
          })
          .catch(() => {
            if (!stopped) send('thread/realtime/appendSpeech', { threadId, text: 'I could not reach Agent. Start it on your computer.' })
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
    clientInfo: { name: 'agent_voice', title: 'Agent', version: '1.0.0' },
    capabilities: { experimentalApi: true }
  })
  return stop
}
