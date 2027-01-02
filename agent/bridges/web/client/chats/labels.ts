import type { Card, Thread } from './types'
import { button, el } from '../ui'

export function providerBadge(key: string, project?: string) {
  const [provider, ...instance] = key.split(':')[0].split(/[-_]/)
  const capitalize = (word: string) => word.charAt(0).toUpperCase() + word.slice(1)
  const name = capitalize(provider)
  const account = instance.map(capitalize).join(' ')
  const img = el('img', 'provider-icon')
  img.src = provider === 'claude' ? '/claude.png' : '/codex.png'
  img.alt = project === undefined ? '' : name
  img.title = img.alt
  img.width = img.height = 20
  const parts = project === undefined ? [name, account] : [account, projectLabel(project)]
  return { icon: img, account, label: parts.filter(Boolean).join(' · ') }
}

export function projectLabel(project: string) {
  return project.toLowerCase()
}

export function projectInfo(row: Card) {
  const { icon, account, label } = providerBadge(row.session, row.project)
  const info = el('span', 'project-info')
  info.title = icon.title = [icon.alt, label].filter(Boolean).join(' · ')
  const project = projectLabel(row.project)
  const text = el('span')
  if (account && project) text.append(el('span', 'project-account', account + ' · '))
  text.append(project || account || icon.alt)
  info.append(icon, text)
  return info
}

export function threadName(title: string) {
  const name = el('span', 'thread-name', title || 'Untitled conversation')
  name.title = title
  return name
}

export function threadButton(key: string, { title, project }: Thread, action: () => unknown) {
  const label = el('span', 'thread-label')
  const { icon, label: detail } = providerBadge(key, project)
  label.append(threadName(title))
  if (detail) label.append(el('small', 'thread-info', detail))
  const b = button('', action)
  b.className = 'thread-button'
  b.append(icon, label)
  return b
}
