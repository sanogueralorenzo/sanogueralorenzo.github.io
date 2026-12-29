import { ArrowUpRight, Square, createElement } from 'lucide'
import { projectLabel, providerBadge, threadName } from '../chats/labels'
import type { Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { button, el } from '../ui'
import { previewText } from './format'
import { openHistory } from './history'

function cardTitle(row: Card, prompt?: string) {
  const { icon, account, label } = providerBadge(row.session, row.project)
  const chip = el('span', 'project-chip')
  chip.title = icon.title = [icon.alt, label].filter(Boolean).join(' · ')
  const project = projectLabel(row.project)
  const text = el('span')
  if (account && project) text.append(el('span', 'project-account', account + ' · '))
  text.append(project || account || icon.alt)
  chip.append(icon, text)
  const repeated = row.title && prompt?.trimStart().replace(/\s+/g, ' ').startsWith(row.title)
  return repeated ? [chip] : [chip, threadName(row.title)]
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

function heading(row: Card, title: HTMLButtonElement, current: boolean) {
  const header = el('div', 'source')
  title.className = 'card-title'
  header.append(title)
  const working = row.state === 'working' || row.state === 'reconnecting'
  if (!working && (current || !isUnread(row.session, row.unread))) return header

  const status = el('span', working ? 'card-status busy' : 'card-status')
  if (row.state === 'working' && row.canStop && row.turn !== null) {
    const stop = button('Stop', () => api('stop', { key: row.id, turn: row.turn }), Square)
    stop.className = 'stop'
    stop.ariaDescription = 'Working · ' + (row.title || projectLabel(row.project))
    stop.append(status)
    header.append(stop)
  } else {
    status.setAttribute('role', 'img')
    status.ariaLabel = status.title = working ? 'Working' : 'Unread'
    header.append(status)
  }
  return header
}

export function compactCard(row: Card) {
  const { session } = row
  const card = el('section', 'bubble compact')
  const select = () => replyTo(session, { focus: false })
  const title = button('', select)
  title.append(...cardTitle(row))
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

export function selectedCard(row: Card, prompt?: string) {
  const card = el('section', 'bubble current')
  card.ariaCurrent = 'true'
  const open = button('', () => openHistory(row.session))
  open.append(...cardTitle(row, prompt), createElement(ArrowUpRight))
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || projectLabel(row.project))
  card.append(heading(row, open, true))
  return card
}
