import { Pin, PinOff } from 'lucide'
import { api, type Row, type Shortcut } from './connection'
import { $, button, dialog, el, icon, previewText, sheet } from './ui'
import { shortcut } from './composer'

const menu = $('#pins')
let pins: Shortcut[] = []

export function label(key: string, title: string) {
  const [agent, ...instance] = key.split(':')[0].split('-')
  const provider = agent === 'claude' ? 'Claude' : 'Codex'
  return [provider, ...instance].join(' ') + ' · ' + (title || 'Untitled conversation')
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
  const name = label(row.session, row.title)
  const title = el('span', '', name)
  title.title = name
  const pin = button('Pin conversation', () =>
    pin.getAttribute('aria-pressed') === 'true' ? change(row.session, false) : change(row.id, true),
  )
  pin.dataset.pin = row.session
  mark(pin)
  line.append(title, pin)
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
    const name = label(pin.key, pin.title)
    row.append(
      button(name, async () => {
        const { text } = await api('pinPreview', { key: pin.key })
        if (!dialog.open || !list.isConnected) return
        dialog.close()
        shortcut(pin.key, previewText(text) || name)
      }),
      button('Unpin conversation', () => change(pin.key, false), PinOff),
    )
    list.append(row)
  }
  sheet('Pinned conversations', list)
}
menu.onclick = showPins
