import { ArrowLeft, ArrowLeftRight, LayoutGrid, Paperclip, Search, Settings, SquarePen } from 'lucide'
import type { Chats } from './types'
import { attachmentBar, call, newChat } from '../composer'
import { $, button, el, icon, toast } from '../ui'
import { isUnread } from './unread'
import { currentDraft } from '../composer/drafts'

const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')

export function navigation(read: () => Chats, openChats: () => void, openSettings: () => void, switchDestination: () => void) {
  const settings = button('Settings', openSettings, Settings, true)
  const search = button('Search', openChats, Search, true)
  const destination = button('Switch', switchDestination, ArrowLeftRight, true)
  destination.ariaLabel = destination.title = 'Switch destination'
  const start = button('New chat', () => {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    const { provider, project } = destinations
    newChat({ provider, project })
  }, SquarePen, true)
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
  actions.append(search, destination, start, attach, call, settings)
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
    const { rows, current: selected, pins } = read()
    const unread =
      rows.some(row => row.session !== selected?.session && isUnread(row)) ||
      pins.some(pin => pin.key !== selected?.session && isUnread(pin) && !rows.some(row => row.session === pin.key))
    switchChat.classList.toggle('unread', unread)
    switchChat.ariaDescription = unread ? 'Unread replies' : null
    start.hidden = !!currentDraft().message.route
  }
}
