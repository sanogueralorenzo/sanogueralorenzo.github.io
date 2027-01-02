import { ChevronLeft, ChevronRight, Paperclip, Search, Settings, SquarePen } from 'lucide'
import type { Chats } from './types'
import { attachmentBar, call, newChat } from '../composer'
import { $, button, el, icon, toast } from '../ui'
import { isUnread } from './unread'
import { currentDraft } from '../composer/drafts'

const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')
const composer = $('#composer')

export function navigation(read: () => Chats, openChats: () => void, openSettings: () => void) {
  const { controls, audio } = attachmentBar
  const settings = button('Settings', openSettings, Settings)
  const search = button('Search', openChats, Search)
  const start = button('New chat', () => {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    const { provider, project } = destinations
    newChat({ provider, project })
  }, SquarePen)
  const actions = el('div')
  let attaching: boolean | undefined
  const attach = button('Attach', () => {
    show(controls)
    back.focus({ preventScroll: true })
  }, Paperclip)
  const back = button('Close actions', () => {
    if (attaching || menu.contains(actions)) return menu.hidePopover()
    show(actions)
    attach.focus({ preventScroll: true })
  }, ChevronLeft)
  function show(row: HTMLElement) {
    back.ariaLabel = back.title = row === controls && !attaching ? 'Back to actions' : 'Close actions'
    menu.replaceChildren(back, row)
  }
  actions.append(attach, search, start, call, settings)
  switchChat.onclick = event => {
    back.autofocus = event.detail === 0
    if (event.detail && switchChat.matches(':focus-visible')) switchChat.blur()
  }
  menu.onbeforetoggle = event => {
    composer.inert = event.newState === 'open'
    if (composer.inert) show(attaching ? controls : actions)
  }
  menu.addEventListener('click', event => {
    const target = event.target instanceof Element && event.target.closest('button')
    if (target && target !== attach && target !== back) menu.hidePopover()
  }, { capture: true })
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
      menu.hidePopover()
      attaching = !!recording
      audio.hidden = attaching
      if (attaching) icon(switchChat, 'Attach', Paperclip)
      else icon(switchChat, 'Chats and actions', ChevronRight)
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
