import { openHistory } from '../conversation/history'
import { Clock3, Pencil, createElement } from 'lucide'
import { newChat } from '../composer'
import { hasDraft, newDrafts } from '../composer/drafts'
import { button, dialog, el } from '../ui'
import { projectLabel, threadButton } from './labels'
import type { Recent, Row, Shortcut } from './types'
import { isUnread } from './unread'

export type Chat = Shortcut & { configuredProject?: boolean; working?: boolean }

export function age(updated: number) {
  const minutes = Math.floor((Date.now() - updated) / 60000)
  if (minutes < 1) return 'now'
  if (minutes < 60) return minutes + 'm'
  if (minutes < 1440) return Math.floor(minutes / 60) + 'h'
  return Math.floor(minutes / 1440) + 'd'
}

export function shortcut(item: Chat, current?: Row) {
  const open = threadButton(item.key, item, () => {
    dialog.close()
    openHistory(item.key)
  })
  open.ariaHasPopup = 'dialog'
  open.dataset.focusKey = 'chat:' + item.key
  if (item.key === current?.session) open.setAttribute('aria-current', 'true')
  const meta = el('small', 'chat-meta')
  if (current?.session !== item.key && isUnread(item.key, item.unread)) {
    const dot = el('span', 'unread-dot')
    dot.setAttribute('role', 'img')
    dot.setAttribute('aria-label', 'Unread')
    meta.append(dot)
  }
  const state = item.working ? 'Working' : hasDraft(item.key) ? 'Draft' : ''
  if (state) {
    const mark = createElement(state === 'Working' ? Clock3 : Pencil)
    mark.removeAttribute('aria-hidden')
    mark.setAttribute('role', 'img')
    mark.setAttribute('aria-label', state)
    meta.title = state
    meta.append(mark)
  }
  if (item.updated) {
    const time = el('time', '', age(item.updated))
    const date = new Date(item.updated)
    time.dateTime = date.toISOString()
    time.title = date.toLocaleString()
    meta.append(time)
  }
  open.append(meta)
  return open
}

export function recentChats(rows: readonly Recent[], selected?: string, previous?: Shortcut) {
  const chats = new Map<string, Chat>()
  if (previous && previous.key !== selected) chats.set(previous.key, previous)
  for (const { session, preview, created, state, unread } of rows) {
    if (!preview) break
    if (session === selected) continue
    chats.set(session, { ...preview, key: session, updated: created, working: state === 'working', unread })
  }

  const drafts = newDrafts().map(({ route, label }) => {
    const resume = button('', () => newChat(route), Pencil)
    resume.append(el('span', 'thread-name', label), el('small', 'chat-meta', 'Draft · ' + projectLabel(route.project)))
    return resume
  })
  return [...drafts, ...Array.from(chats.values()).slice(0, 3).map(item => shortcut(item))]
}
