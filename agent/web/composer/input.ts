import { $, dialog } from '../ui'

export function submits(event: KeyboardEvent) {
  return event.key === 'Enter' && !event.isComposing && !event.shiftKey
}

function canCompose() {
  return !document.querySelector(':modal, :popover-open') && !$('#compose').hidden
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
  back: () => void,
  attach: (file: File) => void,
) {
  document.addEventListener('keydown', event => focusOnTyping(event, text))
  dialog.addEventListener('click', () => {
    if (text.value && canCompose()) text.focus({ preventScroll: true })
  })
  document.addEventListener('mousedown', (e) => {
    if (document.activeElement === text && e.target instanceof Element && e.target.closest('main button, main [role=button], #compose button'))
      e.preventDefault()
  })
  document.addEventListener('keydown', event => {
    if (event.key !== 'Escape' || event.defaultPrevented || event.isComposing || !canCompose()) return
    if (!$('#back-to-chats').hidden) back()
    text.blur()
  })
  text.onkeydown = (e) => {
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
