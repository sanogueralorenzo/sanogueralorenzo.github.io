import { Check, X } from 'lucide'
import { api } from '../../connection'
import type { Row } from '../../chats/types'
import { $, button, el } from '../../ui'
import { submits } from '../../composer/input'

type QueueTarget = { key: string; turn: Row['turn']; queuedId: string; expectedText: string }

export function editQueued(line: HTMLElement, target: QueueTarget) {
  const composer = $('#composer')
  const compose = $('#compose')
  const activity = $('#activity')
  const draft = $<HTMLTextAreaElement>('#compose textarea')
  const editor = el('div', 'message-input')
  editor.id = 'queue-edit'
  const field = el('textarea')
  field.rows = 1
  field.maxLength = draft.maxLength
  field.ariaLabel = 'Edit queued message'
  field.placeholder = 'Edit queued message…'
  field.value = target.expectedText

  function close() {
    editor.remove()
    activity.querySelector('.queued[aria-current]')?.removeAttribute('aria-current')
    activity.inert = false
    compose.hidden = false
    draft.focus({ preventScroll: true })
  }

  const cancel = button('Cancel edit', close, X)
  const save = button('Save edit', async () => {
    const text = field.value.trim()
    if (!text) return
    field.readOnly = true
    cancel.disabled = true
    try {
      if (text !== target.expectedText) await api('editQueued', { ...target, text })
      close()
    } finally {
      field.readOnly = false
      cancel.disabled = false
    }
  }, Check)
  save.className = 'primary'
  field.oninput = () => { save.disabled = !field.value.trim() }
  editor.onkeydown = event => {
    if (event.isComposing) return
    if (event.key === 'Escape') cancel.click()
    else if (event.target === field && submits(event)) {
      event.preventDefault()
      save.click()
    }
  }
  editor.append(cancel, field, save)
  activity.inert = true
  line.ariaCurrent = 'true'
  editor.dataset.queuedId = target.queuedId
  compose.hidden = true
  composer.append(editor)
  field.focus({ preventScroll: true })
  field.setSelectionRange(field.value.length, field.value.length)
  field.scrollTop = field.scrollHeight
}
