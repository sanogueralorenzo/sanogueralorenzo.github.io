import { Archive, createElement } from 'lucide'
import { threadButton } from '../chats/labels'
import type { Card } from '../chats/types'
import { replyTo } from '../composer'
import { currentDraft, hasDraft, selectedSession } from '../composer/drafts'
import { api } from '../connection'
import { $, button, dialog, el, nestedSheet, toast } from '../ui'

const undoDuration = 5000
const pending = new Map<string, Promise<void>>()

export function archiveTransitions(ids?: readonly string[]) {
  if (!ids || !pending.size) return
  const removed = Array.from(pending).filter(([id]) => !ids.includes(id))
  if (removed.length) return Promise.allSettled(removed.map(([, transition]) => transition))
}

function collapse(card: HTMLElement, duration: number) {
  const { height, marginTop, paddingTop, paddingBottom } = getComputedStyle(card)
  card.inert = true
  return card.animate([
    { height, marginTop, paddingTop, paddingBottom, opacity: 1, offset: 0.28, easing: 'cubic-bezier(0.4, 0, 0.2, 1)' },
    { height: '0px', paddingBlock: '0px', marginTop: '0px', opacity: 0 },
  ], { duration, fill: 'forwards' })
}

export function archive(row: Card, card: HTMLElement, activate: () => number) {
  const key = row.id ?? row.session
  if (pending.has(key)) return
  if (hasDraft(row.session)) return toast('Send or clear your draft before archiving.')
  const selected = selectedSession() === row.session
  const duration = activate()
  const transition = api('archive', { key: row.id ?? undefined, session: row.session, since: row.created }).then(async () => {
    if (card.isConnected) await collapse(card, duration).finished
    const page = card.closest('.session-page')
    if (page) card.dispatchEvent(new CustomEvent('archived', { bubbles: true, detail: row.session }))
    showUndo(row, selected, !!page)
  }).finally(() => pending.delete(key))
  pending.set(key, transition)
  return transition
}

function showUndo(row: Card, selected: boolean, older: boolean) {
  const title = row.title || 'Chat'
  const notice = el('div', 'archive-notice')
  notice.setAttribute('role', 'status')
  const timer = el('div', 'archive-timer')
  timer.style.setProperty('--undo-duration', undoDuration + 'ms')
  timer.setAttribute('role', 'img')
  timer.ariaLabel = 'Archived'
  timer.append(createElement(Archive))
  const undo = button('Undo', async () => {
    await api('unarchive', { key: row.session })
    dismiss()
    if (older) $('#timeline').dispatchEvent(new CustomEvent('restored', { detail: row }))
    if (selected && !currentDraft().hasContent) replyTo(row.session, { focus: false })
  })
  undo.ariaDescription = 'Restore ' + title
  notice.append(timer, el('span', '', title), undo)

  const frames = [{ height: '0px', opacity: 0 }, { height: 'var(--control)', opacity: 1 }]
  const previous = $('#dock .archive-notice')
  if (previous) previous.replaceWith(notice)
  else {
    $('#dock').append(notice)
    notice.animate(frames, { duration: 160, easing: 'ease-out' })
  }
  const timeout = window.setTimeout(dismiss, undoDuration)
  function dismiss() {
    clearTimeout(timeout)
    if (!notice.isConnected || notice.inert) return
    notice.inert = true
    notice.animate(frames, { duration: 160, direction: 'reverse', easing: 'ease-out', fill: 'forwards' })
      .onfinish = () => notice.remove()
  }
}

export async function archivedChats(back: () => void) {
  const list = el('div', 'chat-list')
  nestedSheet('Archived chats', back, list)
  const { items, incomplete } = await api('archived')
  if (!list.isConnected) return
  for (const chat of items.toSorted((a, b) => b.updated - a.updated)) {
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
