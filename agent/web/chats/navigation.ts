import {
  Activity, ArrowLeft, CircleAlert, Folder, LayoutGrid, Paperclip, Settings, SquarePen,
} from 'lucide'
import type { Row } from '../connection'
import { attachmentBar, call, cancel, newChatRoute, selectChat } from '../composer'
import { $, button, dialog, icon, sheet, toast } from '../ui'
import { threadButton } from './labels'
import { threadControls } from './thread'
import { isUnread } from './unread'
import { pickDestination } from './newChat'
import { openSettings } from './settings'
import type { Chats, ChangePin } from './index'

const active = $('#active')
const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')
const choose = $('#choose-project')

function renderBackgroundChats(rows: readonly Row[], focused?: Row) {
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

export function navigation(read: () => Chats, openChats: () => void, openModels: () => void, change: ChangePin) {
  const controls = threadControls(openChats, openModels)
  const settings = button('Settings', () => openSettings(read, change), Settings, true)
  icon(choose, 'Choose a project', Folder)
  choose.append('Choose a project')
  function chooseProject() {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    pickDestination(destinations)
  }
  choose.onclick = chooseProject
  const start = button('New chat', chooseProject, SquarePen, true)
  icon(switchChat, 'Chats and actions', LayoutGrid)
  switchChat.onclick = event => {
    controls.title.autofocus = event.detail === 0
    if (event.detail && switchChat.matches(':focus-visible')) switchChat.blur()
  }
  const attach = button('Attach', () => {
    menu.replaceChildren(back, attachmentBar())
    back.focus({ preventScroll: true })
  }, Paperclip, true)
  const back = button('Back to actions', () => {
    showActions()
    attach.focus({ preventScroll: true })
  }, ArrowLeft)
  function showActions() {
    menu.replaceChildren(controls.thread, start, cancel, call, attach, settings)
  }
  menu.onbeforetoggle = event => {
    if (event.newState === 'open') showActions()
  }
  menu.onclick = event => {
    const target = event.target instanceof Element && event.target.closest('button')
    if (target && target !== attach && target !== back) menu.hidePopover()
  }
  document.addEventListener('keydown', event => {
    if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.altKey || event.shiftKey) return
    if (dialog.open || !switchChat.getClientRects().length) return
    event.preventDefault()
    if (menu.matches(':popover-open')) menu.hidePopover()
    openChats()
  })

  return (previous?: Row) => {
    const { rows, current: selected, pins, destinations } = read()
    renderBackgroundChats(rows, selected)
    const unread =
      rows.some(row => row.session !== selected?.session && isUnread(row.session, row.unread)) ||
      pins.some(pin => pin.key !== selected?.session && isUnread(pin.key, pin.unread))
    for (const target of [switchChat, controls.title]) {
      target.classList.toggle('unread', unread)
      target.ariaDescription = unread ? 'Unread replies' : null
    }
    const route = newChatRoute()
    controls.render(selected, previous, route)
    choose.hidden = !!selected || !!route || !destinations
  }
}
