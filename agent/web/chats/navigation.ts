import { MessagesSquare, Search, Settings } from 'lucide'
import type { Row, Shortcut } from './types'
import { call, newChatRoute, selectedSession } from '../composer'
import { $, button, dialog, el, icon } from '../ui'
import { threadControls } from './thread'
import { isUnread } from './unread'
import { newChatControls } from './newChat'
import { recentChats } from './shortcuts'
import { openSettings } from './settings'
import type { Chats, ChangePin } from './index'

const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')

export function navigation(read: () => Chats, openChats: (search?: boolean) => void, openModels: () => void, change: ChangePin) {
  const controls = threadControls(openChats, openModels)
  const settings = button('Settings', () => openSettings(read, change), Settings, true)
  const search = button('Search', () => openChats(true), Search, true)
  const recent = el('div', 'chat-list recents')
  recent.setAttribute('role', 'group')
  recent.ariaLabel = 'Recent chats and drafts'
  const actions = el('div', 'chat-tools')
  let last: Shortcut | undefined

  const start = newChatControls(read)
  actions.append(search, start.create, start.change, call, settings)
  menu.append(controls.thread, recent, actions)
  icon(switchChat, 'Chats', MessagesSquare)
  switchChat.onclick = event => {
    controls.title.autofocus = event.detail === 0
    if (event.detail && switchChat.matches(':focus-visible')) switchChat.blur()
  }
  menu.onbeforetoggle = event => {
    if (event.newState !== 'open') return recent.replaceChildren()
    recent.replaceChildren(...recentChats(read().rows, selectedSession(), last))
    recent.scrollTop = 0
  }
  menu.onclick = event => {
    if (event.target instanceof Element && event.target.closest('button')) menu.hidePopover()
  }
  document.addEventListener('keydown', event => {
    if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.altKey || event.shiftKey) return
    if (dialog.open || !switchChat.getClientRects().length) return
    event.preventDefault()
    document.querySelector<HTMLElement>('.composer-menu:popover-open')?.hidePopover()
    openChats(true)
  })

  return (previous?: Row) => {
    const { rows, current: selected, pins, destinations } = read()
    if (previous && previous.session !== selected?.session) {
      const { session: key, title, project, created: updated } = previous
      last = { key, title, project, updated }
    }
    const unread =
      rows.some(row => row.session !== selected?.session && isUnread(row.session, row.unread)) ||
      pins.some(pin => pin.key !== selected?.session && isUnread(pin.key, pin.unread))
    switchChat.classList.toggle('unread', unread)
    switchChat.ariaDescription = unread ? 'Unread replies' : null
    const route = newChatRoute()
    controls.render(selected, previous, route)
    start.render(selected, route, destinations)
  }
}
