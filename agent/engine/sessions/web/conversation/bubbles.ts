import { CornerUpLeft, Square, createElement } from 'lucide'
import { projectLabel, providerBadge, threadName } from '../chats/labels'
import { isActive, type Card, type Row } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { button, el } from '../ui'
import { age } from '../chats/shortcuts'
import { appendApproval } from './approval'
import { cardActions } from './swipe'
import { previewText } from './format'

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

export function summary(row: Card | Row): Card {
  const { id, session, title, project, configuredProject, state, turn, canStop, unread, created, completed } = row
  return {
    id, session, title, project, configuredProject, state, turn, canStop, unread, created, completed,
    answer: row.answer.trimStart().slice(0, 512) || ('images' in row && row.images.includes('generated') ? 'Image' : ''),
    progress: row.progress?.slice(0, 512), approval: row.approval,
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

function heading(row: Card, title: HTMLElement, current: boolean) {
  const header = el('div', 'source')
  title.className = 'card-title'
  if (current && title instanceof HTMLButtonElement) title.append(createElement(CornerUpLeft))
  title.append(threadName(row.title))
  if (!current && isUnread(row)) {
    const unread = el('span', 'unread-dot')
    unread.setAttribute('role', 'img')
    unread.ariaLabel = unread.title = 'Unread'
    title.append(unread)
  }
  title.append(projectInfo(row))
  header.append(title)
  const status = el('span', 'card-status')
  if (row.approval) status.append(el('span', 'review', 'Review'))
  else {
    if (isActive(row)) {
      const indicator = el('span', 'busy')
      indicator.setAttribute('role', 'img')
      indicator.ariaLabel = indicator.title = row.state === 'reconnecting' ? 'Reconnecting' : 'Working'
      status.append(indicator)
    }
    const updated = row.created
    const time = el('time', '', age(updated))
    time.dateTime = new Date(updated).toISOString()
    time.title = new Date(updated).toLocaleString()
    status.append(time)
  }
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
    : row.state === 'working' ? row.progress || 'Working…'
    : row.state === 'stopped' ? 'Stopped' : row.state === 'failed' ? 'Couldn’t finish' : row.answer
  const preview = previewText(text, 300)
  card.querySelector('.reply-preview')!.textContent = preview
  card.querySelector<HTMLElement>('.card-title')!.ariaDescription = preview
}

export function compactCard(row: Card) {
  const card = el('section', 'bubble compact')
  card.dataset.session = row.session
  const select = () => replyTo(row.session)
  const title = button('', select)
  const header = heading(row, title, false)
  cardActions(card, header, row)
  card.append(header)
  if (row.approval) appendApproval(card, row)
  else if (row.answer || row.state !== 'ready') {
    card.append(el('span', 'reply-preview'))
    updatePreview(card, row)
  }
  card.onclick = event => {
    if (event.target instanceof Element && !event.target.closest('button, .approval')) select()
  }
  return card
}

export function historyHeading(row: Card) {
  return heading(row, el('div'), true)
}

export function selectedCard(row: Card, openHistory: () => void) {
  const card = el('section', 'bubble current')
  card.dataset.session = row.session
  card.ariaCurrent = 'true'
  const open = button('', openHistory)
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || projectLabel(row.project))
  const header = heading(row, open, true)
  cardActions(card, header, row)
  card.append(header)
  return card
}
