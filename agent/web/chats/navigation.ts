import {
  Activity, ArrowLeft, CircleAlert, EllipsisVertical, Folder, LayoutGrid, MessagesSquare,
  Paperclip, Plus, Settings,
} from 'lucide'
import type { Row } from '../connection'
import { attachmentBar, call, cancel, newChatRoute, selectChat } from '../composer'
import { $, button, dialog, icon, mobile, sheet, threadButton, threadLabel, toast } from '../ui'
import { isUnread } from './unread'
import { pickDestination } from './newChat'
import { openSettings } from './settings'
import type { Chats, ChangePin } from './index'

const active = $('#active')
const thread = $('#thread')
const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')
const choose = $('#choose-project')
const settings = $('#settings')

function renderActivity(rows: readonly Row[], focused?: Row) {
  const working = rows.filter((r) => r.state === 'working' && r.session !== focused?.session)
  active.hidden = !working.length
  if (!working.length) {
    active.onclick = null
    return
  }
  const approval = working.some((r) => r.approval)
  const label = approval ? 'Approval needed' : working.length + ' working'
  if (active.title !== label) {
    icon(active, label, approval ? CircleAlert : Activity)
    active.append(label)
  }
  active.onclick = () => {
    if (working.length === 1) return selectChat(working[0])
    sheet(
      'In progress',
      ...working.map((r) =>
        threadButton(
          r.session,
          r.approval ? { title: 'Approval · ' + r.title, project: r.project } : r,
          () => {
            dialog.close()
            selectChat(r)
          },
        ),
      ),
    )
  }
}

export function navigation(read: () => Chats, openChats: () => void, change: ChangePin) {
  const chatsAction = button('Chats', openChats, MessagesSquare, true)
  settings.hidden = false
  settings.onclick = () => openSettings(read, change)
  icon(choose, 'Choose a project', Folder)
  choose.append('Choose a project')
  function chooseProject() {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    pickDestination(destinations)
  }
  choose.onclick = chooseProject
  const start = button('New chat', chooseProject, Plus, true)
  icon($('#attach'), 'Attach', Paperclip)
  const attach = button('Attach', () => {
    menu.replaceChildren(back, attachmentBar())
    back.focus({ preventScroll: true })
  }, Paperclip, true)
  const back = button('Back to actions', () => {
    showActions()
    attach.focus({ preventScroll: true })
  }, ArrowLeft)
  function showActions() {
    menu.replaceChildren(chatsAction, start, cancel, call, attach, settings)
  }
  menu.onbeforetoggle = event => {
    if (event.newState !== 'open') return
    if (mobile.matches) showActions()
    else menu.replaceChildren(attachmentBar())
  }
  menu.onclick = event => {
    const target = event.target instanceof Element && event.target.closest('button')
    if (target && target !== attach && target !== back) menu.hidePopover()
  }
  function layoutMenu() {
    icon(cancel, 'Cancel new chat', ArrowLeft)
    icon(settings, 'Settings', mobile.matches ? Settings : EllipsisVertical)
    if (mobile.matches) {
      cancel.remove()
      cancel.append('Back')
      $('#dock').append(active)
      call.remove()
      settings.remove()
      settings.append('Settings')
    } else {
      $('header').prepend(cancel)
      $('header').append(active, call, settings)
    }
    if (menu.matches(':popover-open')) menu.hidePopover()
    if (mobile.matches) icon(switchChat, 'Chats and actions', LayoutGrid)
    else icon(switchChat, 'Chats', MessagesSquare)
    switchChat.popoverTargetElement = mobile.matches ? menu : null
    switchChat.ariaHasPopup = mobile.matches ? null : 'dialog'
    switchChat.onclick = mobile.matches ? null : openChats
  }
  layoutMenu()
  mobile.addEventListener('change', layoutMenu)
  switchChat.setAttribute('aria-keyshortcuts', 'Control+k Meta+k')
  document.addEventListener('keydown', event => {
    if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.altKey || event.shiftKey) return
    if (dialog.open || !switchChat.getClientRects().length) return
    event.preventDefault()
    if (menu.matches(':popover-open')) menu.hidePopover()
    openChats()
  })

  return (previous?: Row) => {
    const { rows, current: selected, pins, destinations } = read()
    renderActivity(rows, selected)
    const unread =
      rows.some(row => row.session !== selected?.session && isUnread(row.session, row.unread)) ||
      pins.some(pin => pin.key !== selected?.session && isUnread(pin.key, pin.unread))
    for (const target of [switchChat, chatsAction]) {
      target.classList.toggle('unread', unread)
      target.ariaDescription = unread ? 'Unread replies' : null
    }
    const route = newChatRoute()
    if (selected) {
      if (selected.session !== previous?.session || selected.title !== previous.title || selected.project !== previous.project)
        thread.replaceChildren(...threadLabel(selected.session, selected))
    } else if (route) {
      thread.replaceChildren(...threadLabel(route.provider, { title: 'New chat', project: route.project }))
    } else thread.replaceChildren()
    choose.hidden = !!selected || !!route || !destinations
    thread.hidden = !selected && !route
  }
}
