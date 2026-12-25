import { Pin, PinOff } from 'lucide'
import { api, type Row, type Shortcut } from './connection'
import { $, button, dialog, el, icon, sheet, threadButton } from './ui'
import { selectChat } from './composer'

const menu = $('#pins')
let pins: Shortcut[] = []

let current: Row | undefined
const pin = button('Pin conversation', () => {
  if (!current) return
  return pin.ariaPressed === 'true' ? change(current.session, false) : change(current.id, true)
})
pin.id = 'pin'
pin.hidden = true
$('#thread').append(pin)

export function setPinTarget(row?: Row) {
  current = row
  pin.hidden = !row
  if (!row) return
  const pinned = pins.some((p) => p.key === row.session)
  pin.ariaPressed = String(pinned)
  icon(pin, pinned ? 'Unpin conversation' : 'Pin conversation', Pin)
}

async function change(key: string, allow: boolean) {
  const data = await api('pin', { key, allow })
  setPins(data.pins)
}

export function setPins(items: Shortcut[]) {
  pins = items
  menu.hidden = pins.length === 0
  icon(menu, 'Pinned conversations', Pin)
  menu.append(String(pins.length))
  setPinTarget(current)
  if (dialog.open && dialog.querySelector('.shortcuts')) showPins()
}

function showPins() {
  if (!pins.length) return dialog.close()
  const list = el('div', 'shortcuts')
  for (const pin of pins) {
    const row = el('div')
    row.append(
      threadButton(pin.key, pin, async () => {
        const chat = await api('chat', { key: pin.key })
        if (!dialog.open || !list.isConnected) return
        dialog.close()
        selectChat(chat)
      }),
      button('Unpin conversation', () => change(pin.key, false), PinOff),
    )
    list.append(row)
  }
  sheet('Pinned conversations', list)
}
menu.onclick = showPins
