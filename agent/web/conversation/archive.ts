import { threadButton } from '../chats/labels'
import type { Card } from '../chats/types'
import { replyTo, selectedSession } from '../composer'
import { currentDraft, hasDraft } from '../composer/drafts'
import { api } from '../connection'
import { $, button, dialog, el, sheet, toast } from '../ui'

function collapse(card: HTMLElement, duration: number) {
  const { height, marginTop, paddingTop, paddingBottom } = getComputedStyle(card)
  card.inert = true
  return card.animate([
    { height, marginTop, paddingTop, paddingBottom, opacity: 1, offset: 0.28, easing: 'cubic-bezier(0.4, 0, 0.2, 1)' },
    { height: '0px', paddingBlock: '0px', marginTop: '0px', opacity: 0 },
  ], { duration, fill: 'forwards' })
}

export async function archive(row: Card, card: HTMLElement, duration: number) {
  const busy = () => hasDraft(row.session) || (selectedSession() === row.session && currentDraft().sending)
  const warning = 'Send or clear your draft before archiving.'
  if (busy()) return toast(warning)
  const animation = duration ? collapse(card, duration) : null
  const selected = selectedSession() === row.session
  try {
    if (animation) {
      await animation.finished
      if (busy()) throw Error(warning)
    }
    await api('archive', { key: row.id })
  } catch (error) {
    animation?.cancel()
    card.inert = false
    throw error
  }
  const notice = el('div', 'archive-notice')
  notice.setAttribute('role', 'status')
  const label = el('span', '', row.title || 'Chat')
  const target = selectedSession()
  const undo = button('Undo', async () => {
    await api('unarchive', { key: row.session })
    notice.remove()
    const { message } = currentDraft()
    const switched = target && target !== row.session && message.session !== target
    if (selected && !switched && !message.route && !message.text && !message.file)
      replyTo(row.session, { focus: false })
  })
  notice.append(label, 'archived', undo)
  $('footer .archive-notice')?.remove()
  $('footer').append(notice)
  window.setTimeout(() => notice.remove(), 5000)
}

export async function archivedChats() {
  const list = el('div', 'chat-list')
  sheet('Archived chats', list)
  const { items, incomplete } = await api('archived')
  if (!list.isConnected) return
  for (const chat of items.sort((a, b) => b.updated - a.updated)) {
    const restore = threadButton(chat.key, chat, async () => {
      await api('unarchive', { key: chat.key })
      if (!list.isConnected) return
      dialog.close()
      replyTo(chat.key)
    })
    restore.title = 'Restore ' + chat.title
    restore.append(el('span', 'chat-meta', 'Restore'))
    list.append(restore)
  }
  if (incomplete) list.append(el('p', '', 'Some chats are unavailable.'))
  else if (!items.length) list.append(el('p', '', 'No archived chats'))
}
