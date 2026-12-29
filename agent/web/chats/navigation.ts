import { ArrowLeft, LayoutGrid, Paperclip, Search, Settings } from 'lucide'
import type { Chats, ChangePin } from './types'
import { attachmentBar, call, newChatRoute } from '../composer'
import { $, button, el, icon } from '../ui'
import { isUnread } from './unread'
import { newChatControls } from './newChat'
import { openSettings } from './settings'

const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')

export function navigation(read: () => Chats, openChats: () => void, openModels: () => void, change: ChangePin) {
  const settings = button('Settings', () => openSettings(read, change, openModels), Settings, true)
  const search = button('Search', openChats, Search, true)
  const start = newChatControls(read)
  const actions = el('div', 'chat-tools')
  const attach = button('Attach', () => {
    menu.replaceChildren(attachmentBar)
    back.focus({ preventScroll: true })
  }, Paperclip, true)
  const back = button('Back to actions', () => {
    menu.replaceChildren(actions)
    attach.focus({ preventScroll: true })
  }, ArrowLeft)
  attachmentBar.prepend(back)
  actions.append(search, start.create, start.change, attach, call, settings)
  icon(switchChat, 'Chats and actions', LayoutGrid)
  switchChat.onclick = event => {
    search.autofocus = event.detail === 0
    if (event.detail && switchChat.matches(':focus-visible')) switchChat.blur()
  }
  menu.onbeforetoggle = event => {
    if (event.newState === 'open') menu.replaceChildren(actions)
  }
  menu.onclick = event => {
    const target = event.target instanceof Element && event.target.closest('button')
    if (target && target !== attach && target !== back) menu.hidePopover()
  }
  document.addEventListener('keydown', event => {
    if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.altKey || event.shiftKey) return
    if (document.querySelector(':modal') || !switchChat.getClientRects().length) return
    event.preventDefault()
    menu.hidePopover()
    openChats()
  })

  return () => {
    const { rows, current: selected, pins, destinations } = read()
    const unread =
      rows.some(row => row.session !== selected?.session && isUnread(row.session, row.unread)) ||
      pins.some(pin => pin.key !== selected?.session && isUnread(pin.key, pin.unread))
    switchChat.classList.toggle('unread', unread)
    switchChat.ariaDescription = unread ? 'Unread replies' : null
    start.render(selected, newChatRoute(), destinations)
  }
}
