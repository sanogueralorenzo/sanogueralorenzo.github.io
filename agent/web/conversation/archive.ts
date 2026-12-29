import { threadButton } from '../chats/labels'
import type { Card } from '../chats/types'
import { replyTo, selectedSession } from '../composer'
import { currentDraft, hasDraft } from '../composer/drafts'
import { api } from '../connection'
import { $, button, dialog, el, sheet, toast } from '../ui'

export async function archive(row: Card) {
  const selected = selectedSession() === row.session
  if (hasDraft(row.session) || (selected && currentDraft().sending))
    return toast('Send or clear your draft before archiving.')
  await api('archive', { key: row.id })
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
