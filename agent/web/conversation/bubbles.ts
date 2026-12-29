import { Square } from 'lucide'
import { projectLabel, providerBadge, threadName } from '../chats/labels'
import type { Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { allChats, openHistory, replyTo } from '../composer'
import { api } from '../connection'
import { button, el } from '../ui'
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

function swipe(node: HTMLElement, session: string) {
  node.addEventListener('touchstart', event => {
    if (event.touches.length !== 1 || (event.target instanceof Element && event.target.closest('.stop'))) return
    const start = event.touches[0]
    node.ontouchend = end => {
      node.ontouchend = null
      const last = end.changedTouches[0]
      if (!end.touches.length && last.clientX - start.clientX > 60 &&
          Math.abs(last.clientY - start.clientY) < 32 && getSelection()?.isCollapsed) replyTo(session)
    }
  }, { passive: true })
}

function heading(row: Card, title: HTMLButtonElement, current: boolean, prompt?: string) {
  const header = el('div', 'source')
  title.className = 'card-title'
  const repeated = row.title && prompt?.trimStart().replace(/\s+/g, ' ').startsWith(row.title)
  if (!repeated) title.append(threadName(row.title))
  const working = row.state === 'working' || row.state === 'reconnecting'
  if (working || (!current && isUnread(row.session, row.unread))) {
    const status = el('span', working ? 'card-status busy' : 'card-status')
    status.setAttribute('role', 'img')
    status.ariaLabel = status.title = working ? 'Working' : 'Unread'
    title.append(status)
  }
  title.append(projectInfo(row))
  header.append(title)
  if (row.state === 'working' && row.canStop && row.turn !== null) {
    const stop = button('Stop', () => api('stop', { key: row.id, turn: row.turn }), Square)
    stop.className = 'stop'
    stop.ariaDescription = row.title || projectLabel(row.project)
    header.append(stop)
  }
  return header
}

export function compactCard(row: Card) {
  const { session } = row
  const card = el('section', 'bubble compact')
  const select = () => replyTo(session, { focus: false })
  const title = button('', select)
  card.append(heading(row, title, false))
  if (row.state === 'ready' && row.answer) {
    const preview = previewText(row.answer, 300)
    title.ariaDescription = preview
    card.append(el('span', 'reply-preview', preview))
  }
  card.onclick = event => {
    if (event.target instanceof Element && !event.target.closest('button')) select()
  }
  swipe(card, session)
  return card
}

export function selectedCard(row: Card, focused: boolean, prompt?: string) {
  const card = el('section', 'bubble current')
  card.ariaCurrent = 'true'
  const open = button('', focused ? allChats : () => openHistory(row.session))
  open.ariaExpanded = String(focused)
  open.setAttribute('aria-controls', 'past')
  open.title = focused ? 'Back to all chats' : 'Chat history · ' + (row.title || projectLabel(row.project))
  card.append(heading(row, open, true, focused ? undefined : prompt))
  return card
}
