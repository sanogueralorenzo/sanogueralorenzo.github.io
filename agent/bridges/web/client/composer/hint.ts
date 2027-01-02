import { ArrowDownLeft } from 'lucide'
import { api } from '../connection'
import type { Row } from '../chats/types'
import type { Activity } from '../conversation/activity'
import { $, button, el } from '../ui'
import { currentDraft } from './drafts'

export function composerHint() {
  const input = $<HTMLTextAreaElement>('#compose textarea')
  const label = el('span')
  const hint = button('Insert suggestion (Tab)', accept, ArrowDownLeft)
  hint.id = 'reply-hint'
  hint.hidden = true
  hint.append(label)
  hint.ariaKeyShortcuts = 'Tab'
  $('#dock').prepend(hint)
  const cache = new Map<string, string>()
  let active: { id: string; controller: AbortController } | undefined

  function clear() {
    active?.controller.abort()
    active = undefined
    hint.hidden = true
    label.textContent = ''
  }

  function accept() {
    if (hint.hidden || input.value || currentDraft().busy) return
    input.value = label.textContent
    input.dispatchEvent(new Event('input'))
    input.focus({ preventScroll: true })
  }

  input.addEventListener('keydown', event => {
    if (!active || event.isComposing) return
    if (event.key === 'Escape') {
      cache.set(active.id, '')
      clear()
    } else if (!hint.hidden && event.key === 'Tab' && !event.shiftKey && !event.altKey && !event.ctrlKey && !event.metaKey) {
      event.preventDefault()
      accept()
    }
  })
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) clear()
  })

  return function update(row?: Row, activity?: Activity) {
    const draft = currentDraft()
    if (!row || row.session !== draft.message.session || document.hidden ||
        row.state !== 'ready' || !row.answer || row.recovery || activity?.queue?.length ||
        activity?.goal?.status === 'active') return clear()
    if (draft.hasContent || draft.busy || draft.failure) {
      if (draft.hasContent) cache.set(row.id, '')
      return clear()
    }
    const { id } = row
    if (active?.id === id) return
    clear()
    const controller = new AbortController()
    active = { id, controller }
    function show(text: string) {
      if (controller.signal.aborted) return
      label.textContent = text
      hint.ariaLabel = 'Insert suggestion: ' + text
      hint.hidden = !text
    }
    const cached = cache.get(id)
    if (cached !== undefined) return show(cached)
    const timer = window.setTimeout(async () => {
      const text = await api('suggestion', { key: id }, controller.signal).catch(() => '')
      if (controller.signal.aborted) return
      cache.set(id, text)
      show(text)
    }, 500)
    controller.signal.addEventListener('abort', () => clearTimeout(timer), { once: true })
  }
}
