import { ArrowUpRight, Reply, createElement } from 'lucide'
import { projectLabel, providerBadge, threadName } from '../chats/labels'
import type { Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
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
    if (event.touches.length !== 1) return
    const start = event.touches[0]
    node.ontouchend = end => {
      node.ontouchend = null
      const last = end.changedTouches[0]
      if (!end.touches.length && last.clientX - start.clientX > 60 &&
          Math.abs(last.clientY - start.clientY) < 32 && getSelection()?.isCollapsed) replyTo(session)
    }
  }, { passive: true })
}

export function compactCard(row: Card) {
  const { session } = row
  const card = button('', () => replyTo(session, { focus: false }))
  card.className = 'bubble'
  swipe(card, session)
  const header = el('span', 'source')
  header.append(...cardTitle(row))
  card.append(header)
  const working = row.state === 'working' || row.state === 'reconnecting'
  if (working || isUnread(session, row.unread)) {
    const status = el('span', 'card-status')
    status.setAttribute('role', 'img')
    status.classList.toggle('busy', working)
    status.ariaLabel = status.title = working ? 'Working' : 'Unread'
    header.append(status)
  }
  if (row.state === 'ready' && row.answer) {
    card.append(el('span', 'reply-preview', previewText(row.answer, 300)))
  }
  return card
}

export function selectedCard(row: Card, prompt?: string) {
  const card = el('section', 'bubble current')
  card.ariaCurrent = 'true'
  const header = el('div', 'source')
  const open = button('', () => openHistory(row.session))
  open.append(...cardTitle(row, prompt), createElement(ArrowUpRight))
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || projectLabel(row.project))
  const reply = button('Reply', () => replyTo(row.session), Reply)
  reply.ariaDescription = row.title || projectLabel(row.project)
  header.append(open, reply)
  card.append(header)
  return card
}
