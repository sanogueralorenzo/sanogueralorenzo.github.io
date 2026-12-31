import type { Thread } from './types'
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

export function age(updated: number) {
  const minutes = Math.floor((Date.now() - updated) / 60000)
  if (minutes < 1) return 'now'
  if (minutes < 60) return minutes + 'm'
  if (minutes < 1440) return Math.floor(minutes / 60) + 'h'
  return Math.floor(minutes / 1440) + 'd'
}

export function timestamp(updated: number) {
  const time = el('time', '', age(updated))
  const date = new Date(updated)
  time.dateTime = date.toISOString()
  time.title = date.toLocaleString()
  return time
}

export function refreshTimes(root: HTMLElement) {
  for (const time of root.querySelectorAll('time')) {
    const label = age(Date.parse(time.dateTime))
    if (time.textContent !== label) time.textContent = label
  }
}

export function unreadDot() {
  const dot = el('span', 'unread-dot')
  dot.setAttribute('role', 'img')
  dot.ariaLabel = dot.title = 'Unread'
  return dot
}
