import { readFileSync, statSync } from 'node:fs'
import { homedir } from 'node:os'
import { isAbsolute, join, resolve, sep } from 'node:path'

const file = join(homedir(), '.agent-remote', 'config.json')

function load() {
  try {
    return JSON.parse(readFileSync(file, 'utf8'))
  } catch (error) {
    if (error.code === 'ENOENT') return {}
    throw Error('Cannot read ' + file, { cause: error })
  }
}

function directory(value) {
  if (typeof value === 'string') {
    if (isAbsolute(value)) return resolve(value)
    if (value === '~' || value.startsWith('~/')) return resolve(homedir(), '.' + value.slice(1))
  }
  throw Error('Use absolute paths or ~/ in ' + file)
}

const config = load()
if (!config || typeof config !== 'object' || Array.isArray(config)) throw Error('Invalid config in ' + file)
const { projects = {} } = config
if (!projects || typeof projects !== 'object' || Array.isArray(projects)) throw Error('Invalid projects in ' + file)
export const workspace = directory(config.workspace ?? process.env.AGENT_REMOTE_CWD ?? process.cwd())
const folders = new Map()
for (const [keyword, path] of Object.entries(projects)) {
  const word = keyword.toLowerCase()
  if (!/^[a-z][a-z0-9_-]*$/.test(word) || folders.has(word)) throw Error('Invalid or duplicate project keyword: ' + keyword)
  folders.set(word, directory(path))
}

export function projectFor(message) {
  const text = message.replace(/https?:\/\/\S+/gi, ' ').toLowerCase()
  for (const word of text.match(/[\p{L}\p{M}\p{N}_-]+/gu) ?? []) {
    if (folders.has(word)) return folders.get(word)
  }
}

export function inProject(session, folder) {
  return !folder || session.cwd === folder || session.cwd?.startsWith(folder + sep)
}

export function checkFolder(folder) {
  if (!statSync(folder, { throwIfNoEntry: false })?.isDirectory()) throw Error('Folder unavailable. Check ' + file)
}
