import { ChevronDown, Play, Square, createElement, type IconNode } from 'lucide'
import { projectLabel, providerBadge, threadName, unreadDot } from '../chats/labels'
import { isActive, type Card, type Row } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { deliver } from '../delivery'
import { button, el } from '../ui'
import { appendApproval } from './approval'
import { cardActions } from './swipe'
import { previewText } from './format'

const stopRing: IconNode = [
  ['circle', { cx: '12', cy: '12', r: '10.5', opacity: '0.2' }],
  ['circle', { cx: '12', cy: '12', r: '10.5', 'stroke-dasharray': '40 26', class: 'busy' }],
  ['rect', { x: '7.5', y: '7.5', width: '9', height: '9', rx: '1.7', stroke: 'none' }],
]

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

function heading(row: Card, title: HTMLButtonElement, current: boolean) {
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
  const stop = row.state === 'working' && row.canStop && row.turn !== null
  const resume = current && row.state === 'stopped' && !!row.turn
  if (row.approval) header.append(el('span', 'card-status review', 'Review'))
  else if (isActive(row) && !stop) {
    const indicator = el('span', 'card-status busy')
    indicator.setAttribute('role', 'img')
    indicator.ariaLabel = indicator.title = row.state === 'reconnecting' ? 'Reconnecting' : 'Working'
    header.append(indicator)
  }
  if (stop || resume) {
    const control = stop
      ? button('Stop', () => api('stop', { key: row.id, turn: row.turn }), row.approval ? Square : stopRing)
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

export function selectedCard(row: Card) {
  const card = el('section', 'bubble current')
  card.dataset.session = row.session
  card.ariaCurrent = 'true'
  const title = el('button')
  title.type = 'button'
  const header = heading(row, title, true)
  title.append(createElement(ChevronDown))
  cardActions(card, header, row)
  card.append(header)
  return card
}
