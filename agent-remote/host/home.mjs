import { readFileSync, statSync } from 'node:fs'
import { homedir } from 'node:os'
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { roots } from './config.mjs'

function projectRoot(cwd) {
  if (cwd === homedir()) return cwd
  try {
    for (let folder = cwd; folder !== homedir(); folder = dirname(folder)) {
      if (roots.has(folder) && statSync(folder, { throwIfNoEntry: false })?.isDirectory()) return folder
      const marker = join(folder, '.git')
      const git = statSync(marker, { throwIfNoEntry: false })
      if (git?.isDirectory()) return null
      if (git?.isFile() && git.size < 4096) {
        const target = readFileSync(marker, 'utf8').match(/^gitdir: (.+)/)?.[1]
        if (target) {
          const path = resolve(folder, target)
          for (const root of roots) {
            if (path.startsWith(join(root, '.git', 'worktrees') + sep)) return root
          }
        }
        return null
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

export function conversations(sessions, available) {
  const ordered = [...sessions]
    .filter(s => available.includes(s.key.split(':')[0]))
    .sort((a, b) => b.updated - a.updated || b.key.localeCompare(a.key))
  const latest = []
  const pinned = []
  const other = []
  const groups = new Map()
  const folders = new Map()
  for (const { cwd, key, title, busy, waiting, updated, pinned: pin } of ordered) {
    if (!cwd || !isAbsolute(cwd)) continue
    if (!folders.has(cwd)) folders.set(cwd, projectRoot(cwd))
    const folder = folders.get(cwd)
    if (folder === undefined && !pin) continue
    const item = { key, title, busy, waiting, updated }
    if (latest.length < 3) latest.push(item)
    if (folder && !groups.has(folder)) groups.set(folder, [])
    if (pin) pinned.push({ ...item, project: folder === homedir() ? 'Home' : basename(folder || cwd) })
    else if (folder) groups.get(folder).push(item)
    else other.push({ ...item, project: basename(cwd) || 'Root' })
  }
  for (const root of roots) {
    if (!groups.has(root) && projectRoot(root) === root) groups.set(root, [])
  }
  const paths = [...groups.keys()]
  const projects = paths.map(id => ({ id, name: projectName(id, paths), sessions: groups.get(id) }))
  return { latest, pinned, projects, other }
}
