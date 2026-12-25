import claude from '@lobehub/icons-static-svg/icons/claude-color.svg'
import codex from '@lobehub/icons-static-svg/icons/codex-color.svg'
import gemini from '@lobehub/icons-static-svg/icons/gemini-color.svg'
import { Pin, PinOff } from 'lucide'
import { api, type Row, type Shortcut } from './connection'
import { $, button, dialog, el, icon, previewText, sheet } from './ui'
import { shortcut } from './composer'

const menu = $('#pins')
let pins: Shortcut[] = []

function providerIcon(key: string) {
  const [provider, ...instance] = key.split(':')[0].split('-')
  const img = el('img')
  img.src = provider === 'claude' ? claude : provider === 'gemini' ? gemini : codex
  img.alt = [provider.charAt(0).toUpperCase() + provider.slice(1), ...instance].join(' ')
  img.title = img.alt
  img.width = img.height = 16
  return img
}

export function threadButton(key: string, title: string, action: () => unknown) {
  const b = button('', action)
  b.append(providerIcon(key), el('span', '', title || 'Untitled conversation'))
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
  const name = row.title || 'Untitled conversation'
  const title = el('span', '', name)
  title.title = name
  const pin = button('Pin conversation', () =>
    pin.getAttribute('aria-pressed') === 'true' ? change(row.session, false) : change(row.id, true),
  )
  pin.dataset.pin = row.session
  mark(pin)
  line.append(providerIcon(row.session), title, pin)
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
      threadButton(pin.key, pin.title, async () => {
        const { text } = await api('pinPreview', { key: pin.key })
        if (!dialog.open || !list.isConnected) return
        dialog.close()
        shortcut(pin.key, previewText(text) || pin.title)
      }),
      button('Unpin conversation', () => change(pin.key, false), PinOff),
    )
    list.append(row)
  }
  sheet('Pinned conversations', list)
}
menu.onclick = showPins
