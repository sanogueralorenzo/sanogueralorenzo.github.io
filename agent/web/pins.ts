import { Pin, PinOff } from 'lucide'
import { api, type Row, type Shortcut, type Thread } from './connection'
import { $, button, dialog, el, icon, sheet, threadLabel } from './ui'
import { selectChat } from './composer'

const menu = $('#pins')
let pins: Shortcut[] = []

export function threadButton(key: string, thread: Thread, action: () => unknown) {
  const b = button('', action)
  b.append(...threadLabel(key, thread))
  return b
}

function mark(b: HTMLButtonElement) {
  const pinned = pins.some((p) => p.key === b.dataset.pin)
  b.setAttribute('aria-pressed', String(pinned))
  icon(b, pinned ? 'Unpin conversation' : 'Pin conversation', Pin)
}

async function change(key: string, allow: boolean) {
  const data = await api('pin', { key, allow })
  setPins(data.pins)
}

export function context(row: Row) {
  const line = el('div', 'context')
  const pin = button('Pin conversation', () =>
    pin.getAttribute('aria-pressed') === 'true' ? change(row.session, false) : change(row.id, true),
  )
  pin.dataset.pin = row.session
  mark(pin)
  line.append(...threadLabel(row.session, row), pin)
  return line
}

export function setPins(items: Shortcut[]) {
  pins = items
  menu.hidden = pins.length === 0
  icon(menu, 'Pinned conversations', Pin)
  menu.append(String(pins.length))
  for (const b of document.querySelectorAll<HTMLButtonElement>('[data-pin]')) mark(b)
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
