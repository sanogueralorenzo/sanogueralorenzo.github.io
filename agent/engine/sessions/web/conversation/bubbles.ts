import { History, Play, Square } from 'lucide'
import { projectLabel, providerBadge, threadName, timestamp, unreadDot } from '../chats/labels'
import { activityTime, isActive, type Card, type Row } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { deliver } from '../delivery'
import { button, el } from '../ui'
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

export function summary(row: Row): Card {
  const { id, session, title, project, configuredProject, state, turn, canStop, unread, created, completed } = row
  const answer = isUnread(row)
    ? row.answer.trimStart().slice(0, 512) || (row.images.includes('generated') ? 'Image' : '')
    : ''
  return {
    id, session, title, project, configuredProject, state, turn, canStop, unread, created, completed,
    answer, progress: row.progress?.slice(0, 512), approval: row.approval,
  }
}

export type Entry = Readonly<{ row: Card; node: HTMLElement }>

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
  title.append(threadName(row.title))
  header.append(title)
  const unread = !current && isUnread(row)
  if (!current && !unread && !row.approval && (row.state === 'ready' || row.state === 'stopped')) {
    header.classList.add('read')
    return header
  }
  if (unread) title.append(unreadDot())
  title.append(projectInfo(row))
  const status = el('span', 'card-status')
  if (row.approval) status.append(el('span', 'review', 'Review'))
  else {
    if (isActive(row)) {
      const indicator = el('span', 'busy')
      indicator.setAttribute('role', 'img')
      indicator.ariaLabel = indicator.title = row.state === 'reconnecting' ? 'Reconnecting' : 'Working'
      status.append(indicator)
    }
    status.append(timestamp(activityTime(row)))
  }
  header.append(status)
  const stop = row.state === 'working' && row.canStop && row.turn !== null
  const resume = current && row.state === 'stopped' && !!row.turn
  if (title instanceof HTMLButtonElement && (stop || resume)) {
    const control = stop
      ? button('Stop', () => api('stop', { key: row.id, turn: row.turn }), Square)
      : button('Resume', () => deliver({ key: row.id, text: 'Continue.' }), Play)
    control.className = 'turn-control'
    control.ariaDescription = row.title || projectLabel(row.project)
    header.append(control)
  }
  return header
}

export function updatePreview(card: HTMLElement, row: Card) {
  const text = row.state === 'reconnecting' ? 'Reconnecting…'
    : row.state === 'working' ? row.progress || 'Working…'
    : row.state === 'failed' ? 'Couldn’t finish' : row.answer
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
  else if (isActive(row) || row.state === 'failed' || (row.answer && isUnread(row))) {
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
  const open = button('Chat history · ' + (row.title || projectLabel(row.project)), openHistory, History)
  open.ariaHasPopup = 'dialog'
  const header = heading(row, open, true)
  cardActions(card, header, row)
  card.append(header)
  return card
}
