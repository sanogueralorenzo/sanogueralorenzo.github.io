import { api } from '../connection'
import type { Row } from '../chats/types'
import { $, button, el } from '../ui'
import { currentDraft } from './drafts'

export function composerHint() {
  const input = $<HTMLTextAreaElement>('#compose textarea')
  const label = el('span')
  const hint = button('Insert suggestion (Tab)', accept, [['path', { d: 'M17 7 7 17M7 7v10h10' }]])
  hint.id = 'reply-hint'
  hint.hidden = true
  hint.append(label)
  hint.ariaKeyShortcuts = 'Tab'
  $('#dock').prepend(hint)
  const dismissed = new Set<string>()
  let selected: Row | null = null
  let revision = 0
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
      dismissed.add(active.id)
      clear()
    } else if (!hint.hidden && event.key === 'Tab' && !event.shiftKey && !event.altKey && !event.ctrlKey && !event.metaKey) {
      event.preventDefault()
      accept()
    }
  })
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) clear()
  })

  return function update(row: Row | null = selected, version = revision) {
    if (version !== revision) clear()
    revision = version
    selected = row
    const draft = currentDraft()
    if (!version || !row || row.session !== draft.message.session || document.hidden) return clear()
    const { id } = row
    if (draft.hasContent) dismissed.add(id)
    if (dismissed.has(id) || draft.busy || draft.failure) return clear()
    if (active?.id === id) return
    clear()
    const controller = new AbortController()
    active = { id, controller }
    const { signal } = controller
    const timer = window.setTimeout(async () => {
      const text = await api('suggestion', { key: id }, signal).catch(() => '')
      if (signal.aborted || !text) return
      label.textContent = text
      hint.ariaLabel = 'Insert suggestion: ' + text
      hint.hidden = false
    }, 500)
    signal.addEventListener('abort', () => clearTimeout(timer), { once: true })
  }
}
