import { statSync } from 'node:fs'
import { homedir } from 'node:os'
import { basename, isAbsolute } from 'node:path'
import { roots, inProject } from './config.mjs'

function isDirectory(path) {
  try {
    return statSync(path).isDirectory()
  } catch {
    return false
  }
}

export function projectList(sessions, available) {
  const recent = [...sessions]
    .filter(s => available.includes(s.key.split(':')[0]))
    .sort((a, b) => b.updated - a.updated || b.key.localeCompare(a.key))
  const pinned = []
  const groups = new Map()
  for (const session of recent) {
    const { cwd } = session
    if (!cwd || !isAbsolute(cwd)) continue
    const folder = roots.find(root => root === cwd || (root !== homedir() && inProject(session, root))) ?? cwd
    if (!groups.has(folder)) groups.set(folder, [])
    const { key, title, busy, waiting } = session
    const item = { key, title, busy, waiting }
    if (session.pinned) pinned.push(item)
    else groups.get(folder).push(item)
  }
  for (const root of roots) if (!groups.has(root)) groups.set(root, [])
  const projects = []
  for (const [id, sessions] of groups) {
    if (!isDirectory(id)) continue
    const name = id === homedir() ? 'Home' : basename(id) || id
    projects.push({ id, name, sessions, configured: roots.includes(id) })
  }
  const names = projects.map(p => p.name)
  for (const project of projects) {
    if (names.indexOf(project.name) !== names.lastIndexOf(project.name)) {
      project.name = project.id
    }
  }
  return { pinned, projects }
}
