import { Mic, Square } from 'lucide'
import { projectLabel, providerBadge, threadName } from '../chats/labels'
import type { Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { button, el } from '../ui'
import { dictateTo } from '../voice/card'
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

function swipe(node: HTMLElement, row: Card) {
  node.addEventListener('touchstart', event => {
    node.ontouchend = null
    if (event.touches.length !== 1 || (event.target instanceof Element && event.target.closest('.stop, .card-mic'))) return
    const start = event.touches[0]
    node.ontouchend = end => {
      node.ontouchend = null
      const last = end.changedTouches[0]
      if (end.touches.length || Math.abs(last.clientY - start.clientY) >= 32 || !getSelection()?.isCollapsed) return
      const distance = last.clientX - start.clientX
      if (distance > 60) replyTo(row.session, { focus: true })
      if (distance < -60) void dictateTo(row)
    }
  }, { passive: true })
}

function heading(row: Card, title: HTMLElement, current: boolean, prompt?: string) {
  const header = el('div', 'source')
  title.className = 'card-title'
  const repeated = row.title && prompt?.trimStart().replace(/\s+/g, ' ').startsWith(row.title)
  if (!repeated) title.append(threadName(row.title))
  title.append(projectInfo(row))
  header.append(title)
  const working = row.state === 'working' || row.state === 'reconnecting'
  if (!working && (current || !isUnread(row.session, row.unread))) return header

  const status = el('span', 'card-status')
  const indicator = el('span', working ? 'busy' : 'unread-dot')
  indicator.setAttribute('role', 'img')
  indicator.ariaLabel = indicator.title = working ? 'Working' : 'Unread'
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

export function compactCard(row: Card) {
  const { session } = row
  const card = el('section', 'bubble compact')
  const select = () => replyTo(session)
  const title = button('', select)
  const header = heading(row, title, false)
  const mic = button('Dictate to ' + (row.title || projectLabel(row.project)), () => dictateTo(row), Mic)
  mic.className = 'card-mic'
  header.append(mic)
  card.append(header)
  if (row.state === 'ready' && row.answer) {
    const preview = previewText(row.answer, 300)
    title.ariaDescription = preview
    card.append(el('span', 'reply-preview', preview))
  }
  card.onclick = event => {
    if (event.target instanceof Element && !event.target.closest('button')) select()
  }
  swipe(card, row)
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
  card.append(heading(row, open, true, prompt))
  return card
}
