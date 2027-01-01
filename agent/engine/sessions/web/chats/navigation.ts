import { ArrowLeft, LayoutGrid, Paperclip, Search, Settings, SquarePen } from 'lucide'
import type { Chats } from './types'
import { attachmentBar, call, newChat } from '../composer'
import { $, button, el, icon, toast } from '../ui'
import { isUnread } from './unread'
import { currentDraft } from '../composer/drafts'

const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')

export function navigation(read: () => Chats, openChats: () => void, openSettings: () => void) {
  const { controls, audio } = attachmentBar
  const settings = button('Settings', openSettings, Settings, true)
  const search = button('Search', openChats, Search, true)
  const start = button('New chat', () => {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    const { provider, project } = destinations
    newChat({ provider, project })
  }, SquarePen, true)
  const actions = el('div', 'chat-tools')
  const attach = button('Attach', () => {
    menu.replaceChildren(controls)
    back.focus({ preventScroll: true })
  }, Paperclip, true)
  const back = button('Back to actions', () => {
    menu.replaceChildren(actions)
    attach.focus({ preventScroll: true })
  }, ArrowLeft)
  controls.prepend(back)
  actions.append(search, start, attach, call, settings)
  let attaching: boolean | undefined
  switchChat.onclick = event => {
    search.autofocus = event.detail === 0
    if (event.detail && switchChat.matches(':focus-visible')) switchChat.blur()
  }
  menu.onbeforetoggle = event => {
    if (event.newState !== 'open') return
    menu.replaceChildren(attaching ? controls : actions)
  }
  menu.onclick = event => {
    const target = event.target instanceof Element && event.target.closest('button')
    if (target && target !== attach && target !== back) menu.hidePopover()
  }
  document.addEventListener('keydown', event => {
    if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.altKey || event.shiftKey) return
    if (currentDraft().recording || document.querySelector(':modal') || !switchChat.getClientRects().length) return
    event.preventDefault()
    menu.hidePopover()
    openChats()
  })

  return () => {
    const { rows, current: selected, pins } = read()
    const { recording, message } = currentDraft()
    if (!!recording !== attaching) {
      attaching = !!recording
      back.hidden = audio.hidden = attaching
      if (attaching) icon(switchChat, 'Attach', Paperclip)
      else icon(switchChat, 'Chats and actions', LayoutGrid)
    }
    const unread = !attaching && (
      rows.some(row => row.session !== selected?.session && isUnread(row)) ||
      pins.some(pin => pin.key !== selected?.session && isUnread(pin) && !rows.some(row => row.session === pin.key))
    )
    switchChat.classList.toggle('unread', unread)
    switchChat.ariaDescription = unread ? 'Unread replies' : null
    start.hidden = !!message.route
  }
}
