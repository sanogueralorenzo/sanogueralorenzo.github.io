import { execFileSync } from 'node:child_process'
import { mkdirSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

const label = 'com.sanogueralorenzo.agentremote.host'
const directory = join(homedir(), '.agent-remote')
const [action, ...args] = process.argv.slice(2)
const launch = (...args) => execFileSync('launchctl', args, { stdio: 'inherit' })

if (action === 'start') {
  mkdirSync(directory, { recursive: true, mode: 0o700 })
  const script = fileURLToPath(new URL('server.mjs', import.meta.url))
  launch('submit', '-l', label, '-e', join(directory, 'host.log'), '--',
    '/usr/bin/env', 'PATH=' + process.env.PATH, 'AGENT_REMOTE_CWD=' + (process.env.AGENT_REMOTE_CWD || process.cwd()), process.execPath, script, ...args)
} else if (action === 'stop') launch('remove', label)
else if (action === 'status') launch('list', label)
else throw Error('Use start, stop or status.')
