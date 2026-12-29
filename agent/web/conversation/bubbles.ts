import { ArrowUpRight, Reply, createElement } from 'lucide'
import { identity, providerBadge, threadName } from '../chats/labels'
import type { Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { replyTo } from '../composer'
import { api } from '../connection'
import { button, el } from '../ui'
import { previewText } from './format'
import { openHistory } from './history'
import { whenVisible } from './visible'

const loadPreview = whenVisible(async node => {
  try {
    const row = await api('message', { key: node.dataset.id })
    node.textContent = previewText(row.answer, 300) || (row.images.includes('generated') ? 'Image' : 'New reply')
  } catch {
    node.textContent = 'New reply'
  }
})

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
  const title = el('span', 'thread-label')
  const { icon, label } = providerBadge(session, row.project)
  const project = el('span', 'card-project')
  project.append(icon, el('span', 'thread-info', label))
  title.append(threadName(row.title), project)
  header.append(title)
  card.append(header)
  const working = row.state === 'working' || row.state === 'reconnecting'
  if (working || isUnread(session, row.unread)) {
    const status = el('span', 'card-status')
    status.setAttribute('role', 'img')
    status.classList.toggle('busy', working)
    status.ariaLabel = status.title = working ? 'Working' : 'Unread'
    header.append(status)
    if (!working) {
      const preview = el('span', 'reply-preview')
      preview.dataset.id = row.id
      card.append(preview)
      loadPreview(preview)
    }
  }
  return card
}

export function selectedCard(row: Card, prompt?: string) {
  const card = el('section', 'bubble current')
  card.ariaCurrent = 'true'
  const header = el('div', 'source')
  const open = button('', () => openHistory(row.session))
  open.append(...identity(row.session, row, prompt), createElement(ArrowUpRight))
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || open.textContent)
  const reply = button('Reply', () => replyTo(row.session), Reply)
  reply.ariaDescription = open.textContent
  header.append(open, reply)
  card.append(header)
  return card
}
