import { existsSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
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

function projectName(cwd) {
  if (cwd === homedir()) return 'Home'
  const folder = projectRoot(cwd)
  if (folder === undefined) return
  if (!folder) return basename(cwd) || 'Root'
  const parent = roots.find(root => root !== homedir() && folder.startsWith(root + sep))
  return parent ? relative(dirname(parent), folder) : basename(folder) || 'Root'
}

export function conversations(sessions, available) {
  const cutoff = Date.now() - 24 * 60 * 60 * 1000
  const ordered = [...sessions]
    .filter(s => available.includes(s.key.split(':')[0]))
    .sort((a, b) => b.updated - a.updated || b.key.localeCompare(a.key))
  const latest = []
  const pinned = []
  const recent = []
  const labels = new Map()
  for (const { cwd, key, title, busy, waiting, updated, pinned: pin } of ordered) {
    if (!cwd || !isAbsolute(cwd) || (!pin && updated <= cutoff && latest.length === 3)) continue
    if (!labels.has(cwd)) labels.set(cwd, projectName(cwd))
    const project = labels.get(cwd)
    if (!project && !pin) continue
    const item = { key, title, busy, waiting, updated, project: project || basename(cwd) }
    if (latest.length < 3) latest.push(item)
    if (pin) pinned.push(item)
    else if (updated > cutoff) recent.push(item)
  }
  return { latest, pinned, recent }
}
