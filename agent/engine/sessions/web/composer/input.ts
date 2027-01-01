import { $, dialog } from '../ui'
import { currentDraft, selectedSession } from './drafts'

export function submits(event: KeyboardEvent) {
  return event.key === 'Enter' && !event.isComposing && !event.shiftKey
}

function canCompose() {
  return !document.querySelector(':modal, :popover-open') && !$('#compose').hidden
}

export function bindSelection(neighbor: (card: Element, up: boolean) => Element | null | Promise<Element | null>) {
  const text = $('#compose textarea')
  document.addEventListener('keydown', async event => {
    if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') return
    if (event.defaultPrevented || event.isComposing || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return
    if (event.target !== text && event.target !== document.body && event.target !== $('main')) return
    const session = selectedSession()
    if (event.target === text && currentDraft().message.text) return
    const ready = () => session && !currentDraft().busy && canCompose() && $('#suggestions').hidden
    if (!ready()) return
    const current = document.querySelector('#timeline .current')
    if (!current) return
    event.preventDefault()
    const next = neighbor(current, event.key === 'ArrowUp')
    const card = next instanceof Promise ? await next : next
    if (card && session === selectedSession() && ready()) card.querySelector<HTMLButtonElement>('.card-title')?.click()
  })
}

function focusOnTyping(event: KeyboardEvent, text: HTMLTextAreaElement) {
  if (event.defaultPrevented || event.isComposing || event.key === ' ') return
  const paste = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'v'
  if (!paste && (event.metaKey || event.ctrlKey || event.altKey) && !event.getModifierState('AltGraph')) return
  if (event.key.length !== 1 && event.key !== 'Dead') return
  document.querySelector<HTMLElement>('.composer-menu:popover-open')?.hidePopover()
  if (event.target instanceof Element && event.target.closest('input, textarea, select, [contenteditable], audio, video')) return
  if (canCompose()) text.focus({ preventScroll: true })
}

export function bindInput(
  text: HTMLTextAreaElement,
  submit: () => Promise<void>,
  cancelNewChat: () => void,
  attach: (files: File[]) => void,
) {
  document.addEventListener('keydown', event => focusOnTyping(event, text))
  dialog.addEventListener('click', () => {
    if (text.value && canCompose()) text.focus({ preventScroll: true })
  })
  document.addEventListener('mousedown', (e) => {
    if (document.activeElement === text && e.target instanceof Element && e.target.closest('main button, main [role=button], #compose button'))
      e.preventDefault()
  })
  text.onkeydown = (e) => {
    if (e.key === 'Escape' && canCompose()) {
      if (currentDraft().message.route && !currentDraft().recording) cancelNewChat()
      text.blur()
    }
    if (submits(e)) {
      e.preventDefault()
      void submit()
    }
  }
  document.addEventListener('paste', (e) => {
    if (!canCompose()) return
    const files = e.clipboardData?.files
    if (files?.length) {
      e.preventDefault()
      attach(Array.from(files))
    }
  })
  document.addEventListener('dragover', (e) => e.preventDefault())
  document.addEventListener('drop', (e) => {
    e.preventDefault()
    if (canCompose() && e.dataTransfer?.files.length) attach(Array.from(e.dataTransfer.files))
  })
}
