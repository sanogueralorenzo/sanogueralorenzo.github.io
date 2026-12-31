import { Clock3, Pencil, createElement } from 'lucide'
import { newChat, replyTo } from '../composer'
import { hasDraft, newDrafts } from '../composer/drafts'
import { button, dialog, el } from '../ui'
import { projectLabel, threadButton, timestamp, unreadDot } from './labels'
import type { Chat, Row } from './types'
import { isUnread } from './unread'

export function shortcut(item: Chat, current?: Row) {
  const open = threadButton(item.key, item, () => {
    dialog.close()
    replyTo(item.key)
  })
  open.dataset.focusKey = 'chat:' + item.key
  if (item.key === current?.session) open.setAttribute('aria-current', 'true')
  const meta = el('small', 'chat-meta')
  if (current?.session !== item.key && isUnread(item)) meta.append(unreadDot())
  const state = item.working ? 'Working' : hasDraft(item.key) ? 'Draft' : ''
  if (state) {
    const mark = createElement(state === 'Working' ? Clock3 : Pencil)
    mark.removeAttribute('aria-hidden')
    mark.setAttribute('role', 'img')
    mark.setAttribute('aria-label', state)
    meta.title = state
    meta.append(mark)
  }
  if (item.updated) meta.append(timestamp(item.updated))
  open.append(meta)
  return open
}

export function draftShortcuts() {
  return newDrafts().map(({ route, label }) => {
    const resume = button('', () => {
      dialog.close()
      newChat(route)
    }, Pencil)
    resume.append(el('span', 'thread-name', label), el('small', 'chat-meta', 'Draft · ' + projectLabel(route.project)))
    return resume
  })
}
