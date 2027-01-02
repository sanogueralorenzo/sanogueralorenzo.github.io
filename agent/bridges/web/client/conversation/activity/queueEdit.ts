import { Check, Plus, X } from 'lucide'
import { api } from '../../connection'
import { $, button, el, icon, toast } from '../../ui'
import { submits } from '../../composer/input'
import type { Queued } from './index'

type QueueTarget = { session: string; queuedId: string; expectedText: string }

export let syncEdit: ((session: string, queue: readonly Queued[]) => void) | undefined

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
  field.value = target.expectedText

  function close() {
    syncEdit = undefined
    editor.remove()
    activity.querySelector('.queued[aria-current]')?.removeAttribute('aria-current')
    activity.inert = false
    compose.hidden = false
    draft.focus({ preventScroll: true })
  }

  const cancel = button('Cancel edit', close, X)
  let available = true
  const save = button('Save edit', async () => {
    const text = field.value.trim()
    if (!text) return
    if (!available) {
      const combined = [draft.value, text].filter(Boolean).join('\n\n')
      if (combined.length > draft.maxLength) return toast('Too long to add to the draft.')
      draft.value = combined
      draft.dispatchEvent(new Event('input'))
      toast('Edit added to draft.')
      return close()
    }
    field.readOnly = true
    cancel.disabled = true
    try {
      if (text !== target.expectedText) await api('editQueued', { ...target, text })
      close()
    } finally {
      field.readOnly = false
      cancel.disabled = false
      if (!available && editor.isConnected) offerDraft()
    }
  }, Check)
  function offerDraft() {
    if (field.value === target.expectedText) return close()
    icon(save, 'Add edit to draft', Plus)
    toast('Queue changed. Tap + to add your edit to the draft.')
  }
  syncEdit = (session, queue) => {
    if (session !== target.session || !available) return
    available = queue.some(item => item.id === target.queuedId && item.editable && item.text === target.expectedText)
    if (!available && !field.readOnly) offerDraft()
  }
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
