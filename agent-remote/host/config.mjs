import { readFileSync, realpathSync, statSync } from 'node:fs'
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
    result.set(keyword, parse(value, keyword))
  }
  return result
}

const alias = /^[a-z][a-z0-9_-]*$/
const folders = keywords('projects', alias, directory)
export const roots = [...new Set([workspace, ...folders.values()])].sort((a, b) => b.length - a.length)
const agents = ['codex', 'claude']
const commands = keywords('commands', /^[!-~]{1,40}$/, agent => {
  if (!agents.includes(agent)) throw Error('Invalid agent in ' + file)
  return agent
})

function agentFor(command) {
  const agent = typeof command === 'string' && commands.get(command.toLowerCase())
  if (!agent) throw Error('Unknown defaultCommand in ' + file)
  return agent
}

export const defaultProvider = config.defaultCommand === undefined ? 'codex' : agentFor(config.defaultCommand)
export const homes = new Map([['codex', process.env.CODEX_HOME]])
if ([...commands.values()].includes('claude')) homes.set('claude', process.env.CLAUDE_CONFIG_DIR)

function existingHome(path) {
  if (statSync(path, { throwIfNoEntry: false })?.isDirectory()) return realpathSync(path)
}

const registered = new Set(agents.map(agent => existingHome(homes.get(agent) || join(homedir(), '.' + agent))))
const instances = keywords('instances', alias, (settings, name) => {
  if (commands.has(name) || !settings || typeof settings !== 'object' || Array.isArray(settings)) {
    throw Error('Invalid or ambiguous instance: ' + name)
  }
  const provider = settings.defaultCommand === undefined ? defaultProvider : agentFor(settings.defaultCommand)
  if (!Object.hasOwn(settings, provider)) throw Error('Missing ' + provider + ' home for ' + name)
  for (const [agent, value] of Object.entries(settings)) {
    if (agent === 'defaultCommand') continue
    if (!agents.includes(agent)) throw Error('Unknown agent for ' + name)
    const home = existingHome(directory(value))
    if (!home) continue
    if (registered.has(home)) throw Error('Duplicate CLI home for ' + name)
    registered.add(home)
    homes.set(agent + '-' + name, home)
  }
  return provider
})

const names = new Map()
for (const [command, agent] of Object.entries(config.commands ?? {})) {
  if (!names.has(agent) || command.toLowerCase() === config.defaultCommand?.toLowerCase()) names.set(agent, command)
}
for (const name of Object.keys(config.instances ?? {})) {
  const instance = name.toLowerCase()
  for (const agent of agents) {
    const label = instances.get(instance) === agent ? name : (names.get(agent) ?? agent) + ' ' + name
    names.set(agent + '-' + instance, label)
  }
}

export function providerLabel(provider) {
  return names.get(provider) ?? provider
}

function prefix(text, keywords) {
  const token = text.split(/\s/, 1)[0].toLowerCase()
  const key = keywords.has(token) ? token : token.replace(/[,:]$/, '')
  if (keywords.has(key)) return { key, rest: text.slice(token.length).trimStart() }
}

export function commandFor(text) {
  const command = prefix(text, commands)
  const instance = prefix(command?.rest ?? text, instances)
  if (!command && !instance) return
  const agent = command ? commands.get(command.key) : instances.get(instance.key)
  const provider = instance ? agent + '-' + instance.key : agent
  const question = instance?.rest ?? command.rest
  if (!question) throw Error('Enter a request after the command.')
  return { provider, question }
}

export function projectFor(message) {
  const text = message.toLowerCase()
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
