import { ChevronRight, createElement } from 'lucide'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { el } from '../ui'
import { markdown } from './format'

function label(working: boolean, ms: number | null) {
  if (working) return 'Earlier updates'
  if (ms == null) return 'Progress updates'
  if (ms < 1000) return 'Worked for <1s'
  const total = Math.round(ms / 1000)
  const hours = Math.floor(total / 3600)
  const minutes = Math.floor(total / 60) % 60
  const seconds = total % 60
  const time = [hours && hours + 'h', minutes && minutes + 'm', seconds && seconds + 's']
  return 'Worked for ' + time.filter(Boolean).join(' ')
}

export function appendProgress(article: HTMLElement, { id, state, durationMs, progressCount, progress }: Row, previous?: HTMLElement) {
  const working = state === 'working'
  const count = working && progress ? progressCount - 1 : progressCount
  if (!count) return
  const details = previous?.querySelector<HTMLDetailsElement>('.progress') || el('details', 'progress')
  const list = details.querySelector('.progress-list') || el('div', 'progress-list')
  if (details.parentElement !== article) {
    const summary = el('summary', '', label(working, durationMs))
    summary.append(createElement(ChevronRight))
    details.replaceChildren(summary, list)
    article.insertBefore(details, article.querySelector(':scope > .answer'))
  }

  let request: Promise<string[]> | undefined
  async function load() {
    if (!details.open) {
      list.replaceChildren()
      return
    }
    if (list.childElementCount >= count) return
    details.ariaBusy = 'true'
    try {
      const updates = await (request ??= api('progress', { key: id }))
      if (!details.isConnected || !details.open) return
      if (!list.childElementCount) list.textContent = updates.length ? '' : 'No updates available.'
      for (const update of updates.slice(list.childElementCount, working ? count : undefined))
        list.append(markdown(update, ''))
    } catch {
      request = undefined
      if (!list.childElementCount) list.textContent = 'Couldn’t load updates. Reopen to retry.'
    } finally {
      details.ariaBusy = 'false'
    }
  }
  details.ontoggle = load
  if (details.open) void load()
}
