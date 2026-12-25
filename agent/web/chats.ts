import { FileText, Pin, PinOff } from 'lucide'
import { api, type Row, type Shortcut } from './connection'
import { selectChat } from './composer'
import { $, button, dialog, el, icon, sheet, threadButton, threadLabel } from './ui'

const thread = $('#thread')
const switchChat = $('#switch-chat')
let pins: Shortcut[] = []
let rows: Row[] = []
let current: Row | undefined

const pin = button('Pin conversation', () => {
  if (!current) return
  return pin.ariaPressed === 'true' ? change(current.session, false) : change(current.id, true)
})
pin.id = 'pin'
pin.hidden = true
thread.after(pin)

async function change(key: string, allow: boolean) {
  const data = await api('pin', { key, allow })
  setPins(data.pins)
}

function updateControls() {
  switchChat.hidden = !pins.length && !rows.some((row) => row !== current)
  const pinned = pins.some((p) => p.key === current?.session)
  if (pin.ariaPressed === String(pinned)) return
  pin.ariaPressed = String(pinned)
  icon(pin, pinned ? 'Unpin conversation' : 'Pin conversation', Pin)
}

export function setPins(items: Shortcut[]) {
  pins = items
  updateControls()
  const list = dialog.querySelector<HTMLElement>('.chat-list')
  if (dialog.open && list) fillList(list)
}

export function renderChats(items: Row[], selected?: Row) {
  rows = items
  if (
    selected &&
    (selected.session !== current?.session ||
      selected.title !== current.title ||
      selected.project !== current.project)
  ) {
    thread.replaceChildren(...threadLabel(selected.session, selected))
  }
  current = selected
  thread.hidden = pin.hidden = !selected
  updateControls()
}

function fillList(list: HTMLElement) {
  list.replaceChildren()
  if (pins.length) list.append(el('h3', '', 'Pinned'))
  for (const item of pins) {
    const row = el('div', 'pinned')
    const open = threadButton(item.key, item, async () => {
      const chat = rows.find((r) => r.session === item.key) || (await api('chat', { key: item.key }))
      if (!dialog.open || !row.isConnected) return
      dialog.close()
      selectChat(chat)
    })
    if (item.key === current?.session) open.setAttribute('aria-current', 'true')
    row.append(open, button('Unpin conversation', () => change(item.key, false), PinOff))
    list.append(row)
  }
  const recent = rows.filter((row) => row !== current && !pins.some((p) => p.key === row.session))
  if (recent.length) list.append(el('h3', '', 'Recent'))
  for (const row of recent) {
    const label = row.configuredProject ? row : { title: row.title, project: 'Other' }
    list.append(
      threadButton(row.session, label, () => {
        dialog.close()
        selectChat(row)
      }),
    )
  }
  if (!list.childElementCount) dialog.close()
}

icon(switchChat, 'Chats', FileText)
switchChat.onclick = () => {
  const list = el('div', 'chat-list')
  fillList(list)
  sheet('Chats', list)
}
