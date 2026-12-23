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
export const workspace = directory(config.workspace ?? process.env.AGENT_REMOTE_CWD ?? process.cwd())

function keywords(field, pattern, parse) {
  const values = config[field] === undefined ? {} : config[field]
  if (!values || typeof values !== 'object' || Array.isArray(values)) throw Error('Invalid ' + field + ' in ' + file)
  const result = new Map()
  for (const [name, value] of Object.entries(values)) {
    const keyword = name.toLowerCase()
    if (!pattern.test(keyword) || result.has(keyword)) throw Error('Invalid or duplicate keyword: ' + name)
    result.set(keyword, parse(value))
  }
  return result
}

const folders = keywords('projects', /^[a-z][a-z0-9_-]*$/, directory)
const commands = keywords('commands', /^[!-~]{1,40}$/, provider => {
  if (!['codex', 'codex-work', 'claude'].includes(provider)) throw Error('Invalid provider in ' + file)
  return provider
})
const { defaultCommand } = config
export const defaultProvider = defaultCommand === undefined ? 'codex' : commands.get(defaultCommand.toLowerCase())
if (!defaultProvider) throw Error('Unknown defaultCommand in ' + file)

export function commandFor(text) {
  const first = text.split(/\s/, 1)[0].toLowerCase()
  const provider = commands.get(first) ?? commands.get(first.replace(/[,:]$/, ''))
  if (!provider) return
  const question = text.slice(first.length).trimStart()
  if (!question) throw Error('Enter a request after the command.')
  return { provider, question }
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
