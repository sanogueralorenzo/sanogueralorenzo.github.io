import { Square } from 'lucide'
import { projectLabel, providerBadge, threadName } from '../chats/labels'
import { isActive, type Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { button, el } from '../ui'
import { cardActions } from './swipe'
import { previewText } from './format'
import { toolLabel } from './tools'

function projectInfo(row: Card) {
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

export function summary(row: Card): Card {
  const { id, session, title, project, configuredProject, state, turn, canStop, unread, created, completed } = row
  return {
    id, session, title, project, configuredProject, state, turn, canStop, unread, created, completed,
    answer: unread ? row.answer.slice(0, 512) : '', progress: typeof row.progress === 'string' ? row.progress.slice(0, 512) : row.progress,
  }
}

export type Entry = { row: Card; node: HTMLElement }

export function showAccounts(cards: readonly Entry[]) {
  const providers = new Map<string, string>()
  const shared = new Set<string>()
  for (const { row: { project, session } } of cards) {
    const provider = session.split(':', 1)[0]
    if (providers.has(project) && providers.get(project) !== provider) shared.add(project)
    providers.set(project, provider)
  }
  for (const { row, node } of cards) {
    const account = node.querySelector<HTMLElement>('.project-account')
    if (account) account.hidden = !shared.has(row.project)
  }
}

function heading(row: Card, title: HTMLElement, current: boolean, prompt?: string) {
  const header = el('div', 'source')
  title.className = 'card-title'
  const repeated = row.title && prompt?.trimStart().replace(/\s+/g, ' ').startsWith(row.title)
  if (!repeated) title.append(threadName(row.title))
  title.append(projectInfo(row))
  header.append(title)
  const working = isActive(row)
  if (!working && (current || !isUnread(row))) return header

  const status = el('span', 'card-status')
  const indicator = el('span', working ? 'busy' : 'unread-dot')
  indicator.setAttribute('role', 'img')
  indicator.ariaLabel = indicator.title = row.state === 'reconnecting' ? 'Reconnecting' : working ? 'Working' : 'Unread'
  status.append(indicator)
  if (title instanceof HTMLButtonElement && row.state === 'working' && row.canStop && row.turn !== null) {
    const stop = button('Stop', () => api('stop', { key: row.id, turn: row.turn }), Square)
    stop.className = 'stop'
    stop.ariaDescription = row.title || projectLabel(row.project)
    status.append(stop)
  }
  header.append(status)
  return header
}

export function updatePreview(card: HTMLElement, row: Card) {
  const text = row.state === 'reconnecting' ? 'Reconnecting…'
    : row.state === 'working' ? row.progress || 'Working…' : row.answer
  const preview = typeof text === 'string' ? previewText(text, 300) : toolLabel(text)
  card.querySelector('.reply-preview')!.replaceChildren(preview)
  card.querySelector<HTMLElement>('.card-title')!.ariaDescription = typeof preview === 'string' ? preview : preview.textContent
}

export function compactCard(row: Card) {
  const card = el('section', 'bubble compact')
  const select = () => replyTo(row.session)
  const title = button('', select)
  const header = heading(row, title, false)
  const working = isActive(row)
  const unread = isUnread(row)
  card.classList.toggle('update', working || unread)
  cardActions(card, header, row)
  card.append(header)
  if (working || (unread && row.state === 'ready' && row.answer)) {
    card.append(el('span', 'reply-preview'))
    updatePreview(card, row)
  }
  card.onclick = event => {
    if (event.target instanceof Element && !event.target.closest('button')) select()
  }
  return card
}

export function historyHeading(row: Card) {
  return heading(row, el('div'), true)
}

export function selectedCard(row: Card, openHistory: () => void, prompt?: string) {
  const card = el('section', 'bubble current')
  card.ariaCurrent = 'true'
  const open = button('', openHistory)
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || projectLabel(row.project))
  const header = heading(row, open, true, prompt)
  cardActions(card, header, row)
  card.append(header)
  return card
}
