import { Archive, createElement } from 'lucide'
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
  showUndo(row, selected)
}

function showUndo(row: Card, selected: boolean) {
  const title = row.title || 'Chat'
  const notice = el('div', 'archive-notice')
  notice.setAttribute('role', 'status')
  const timer = el('div', 'archive-timer')
  timer.setAttribute('role', 'img')
  timer.ariaLabel = 'Archived'
  timer.append(createElement(Archive))
  const undo = button('Undo', async () => {
    await api('unarchive', { key: row.session })
    dismiss()
    const { text, file } = currentDraft().message
    if (selected && !text && !file) replyTo(row.session, { focus: false })
  })
  undo.ariaDescription = 'Restore ' + title
  notice.append(timer, el('span', '', title), undo)

  const animate = matchMedia('(prefers-reduced-motion: no-preference)').matches
  const frames = [{ height: '0px', opacity: 0 }, { height: '44px', opacity: 1 }]
  const previous = $('#dock .archive-notice')
  if (previous) previous.replaceWith(notice)
  else {
    $('#dock').append(notice)
    if (animate) notice.animate(frames, { duration: 180, easing: 'ease-out' })
  }
  const timeout = window.setTimeout(dismiss, 5000)
  function dismiss() {
    clearTimeout(timeout)
    if (!notice.isConnected) return
    notice.inert = true
    if (!animate) return notice.remove()
    notice.animate(frames, { duration: 160, direction: 'reverse', easing: 'ease-out', fill: 'forwards' })
      .onfinish = () => notice.remove()
  }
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
