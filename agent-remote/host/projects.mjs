import { existsSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { roots } from './config.mjs'

const expandedFile = join(homedir(), '.agent-remote', 'expanded')

export function expanded() {
  return existsSync(expandedFile)
}

export function saveLayout(show) {
  if (typeof show !== 'boolean') throw Error('Choose a home layout.')
  if (show) writeFileSync(expandedFile, '', { mode: 0o600 })
  else rmSync(expandedFile, { force: true })
  return {}
}

function projectRoot(cwd) {
  if (cwd === homedir()) return cwd
  try {
    for (let folder = cwd; folder !== homedir(); folder = dirname(folder)) {
      const marker = join(folder, '.git')
      const git = statSync(marker, { throwIfNoEntry: false })
      if (git?.isDirectory()) return folder
      if (git?.isFile() && git.size < 4096) {
        const target = readFileSync(marker, 'utf8').match(/^gitdir: (.+)/)?.[1]
        if (target) {
          const path = resolve(folder, target)
          return roots.find(root => path.startsWith(join(root, '.git', 'worktrees') + sep)) ?? folder
        }
      }
      if (dirname(folder) === folder) break
    }
    if (statSync(cwd, { throwIfNoEntry: false })?.isDirectory()) return null
  } catch {
    return
  }
}

function projectName(id, paths) {
  if (id === homedir()) return 'Home'
  const repo = paths.filter(path => path !== homedir() && id.startsWith(path + sep)).sort().at(-1) ?? id
  let base = dirname(repo)
  let name = relative(base, id)
  while (base !== homedir() && base !== dirname(base) && paths.some(path => path !== id && path.endsWith(sep + name))) {
    base = dirname(base)
    name = relative(base, id)
  }
  return name || 'Root'
}

export function projectList(sessions, available) {
  const recent = [...sessions]
    .filter(s => available.includes(s.key.split(':')[0]))
    .sort((a, b) => b.updated - a.updated || b.key.localeCompare(a.key))
  const latest = []
  const pinned = []
  const groups = new Map()
  const folders = new Map()
  let other
  for (const session of recent) {
    const { cwd, key, title, busy, waiting } = session
    if (!cwd || !isAbsolute(cwd)) continue
    const item = { key, title, busy, waiting }
    if (session.pinned) pinned.push(item)
    if (!folders.has(cwd)) folders.set(cwd, projectRoot(cwd))
    const folder = folders.get(cwd)
    if (latest.length < 3 && (session.pinned || folder !== undefined)) latest.push({ ...item, updated: session.updated })
    if (folder === null && !session.pinned) other ??= item
    if (!folder) continue
    if (!groups.has(folder)) groups.set(folder, [])
    if (!session.pinned) groups.get(folder).push(item)
  }
  for (const root of roots) {
    const folder = projectRoot(root)
    if (folder && !groups.has(folder)) groups.set(folder, [])
  }
  const paths = [...groups.keys()]
  const projects = paths.map(id => ({ id, name: projectName(id, paths), sessions: groups.get(id) }))
  return { latest, pinned, projects, other }
}
