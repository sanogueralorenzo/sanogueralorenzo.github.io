import { $, dialog } from '../ui'
import { currentDraft } from './drafts'

export const touch = matchMedia('(pointer: coarse)')

export function submits(event: KeyboardEvent) {
  return event.key === 'Enter' && !event.isComposing && !event.shiftKey &&
    (event.ctrlKey || event.metaKey || !touch.matches)
}

function canCompose() {
  return !dialog.open && !document.querySelector(':popover-open') && !$('#compose').hidden
}

function focusOnTyping(event: KeyboardEvent, text: HTMLTextAreaElement) {
  if (event.defaultPrevented || event.isComposing || event.key === ' ') return
  const paste = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'v'
  if (!paste && (event.metaKey || event.ctrlKey || event.altKey) && !event.getModifierState('AltGraph')) return
  if (event.key.length !== 1 && event.key !== 'Dead') return
  if (event.target instanceof Element && event.target.closest('input, textarea, select, [contenteditable], audio, video')) return
  if (canCompose()) text.focus({ preventScroll: true })
}

export function bindInput(
  text: HTMLTextAreaElement,
  submit: () => Promise<void>,
  cancelNewChat: () => void,
  attach: (file: File) => void,
) {
  document.addEventListener('keydown', event => focusOnTyping(event, text))
  dialog.addEventListener('click', () => {
    if (text.value && !touch.matches && canCompose()) text.focus({ preventScroll: true })
  })
  document.addEventListener('mousedown', (e) => {
    if (document.activeElement === text && e.target instanceof Element && e.target.closest('main button, main [role=button], #compose button'))
      e.preventDefault()
  })
  text.onkeydown = (e) => {
    if (e.key === 'Escape' && canCompose()) {
      if (currentDraft().route) cancelNewChat()
      text.blur()
    }
    if (submits(e)) {
      e.preventDefault()
      void submit()
    }
  }
  document.addEventListener('paste', (e) => {
    if (!canCompose()) return
    const file = e.clipboardData?.files[0]
    if (file) {
      e.preventDefault()
      attach(file)
    }
  })
  document.addEventListener('dragover', (e) => e.preventDefault())
  document.addEventListener('drop', (e) => {
    e.preventDefault()
    if (canCompose() && e.dataTransfer?.files[0]) attach(e.dataTransfer.files[0])
  })
}
