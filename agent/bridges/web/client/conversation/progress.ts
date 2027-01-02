import { ChevronRight, createElement } from 'lucide'
import { api } from '../connection'
import type { Card, Row } from '../chats/types'
import { el } from '../ui'
import { markdown } from './format'

export type Progress = { id: string; text: string | null; count: number }

export function withProgress(row: Row, update: Progress): Row {
  return { ...row, progress: update.text, progressCount: update.count }
}

export function workingReply(progress: Row['progress'], body = el('div', 'answer working')) {
  if (progress) body.replaceChildren(...markdown(progress, '').childNodes)
  else body.replaceChildren(el('span', 'work-text', 'Working…'))
  body.classList.toggle('waiting', !progress)
  body.setAttribute('role', 'status')
  return body
}

export function updateProgress(article: HTMLElement, row: Row) {
  const working = article.querySelector<HTMLDivElement>(':scope > .working')
  if (!working) return false
  appendProgress(article, row, article)
  workingReply(row.progress, working)
  return true
}

function durationLabel(ms: number | null) {
  if (ms == null) return 'Progress updates'
  if (ms < 1000) return 'Worked for <1s'
  const total = Math.round(ms / 1000)
  const hours = Math.floor(total / 3600)
  const minutes = Math.floor(total / 60) % 60
  const seconds = total % 60
  const time = [hours && hours + 'h', minutes && minutes + 'm', seconds && seconds + 's']
  return 'Worked for ' + time.filter(Boolean).join(' ')
}

export function appendProgress(article: HTMLElement, row: Row | Card, previous?: HTMLElement) {
  const { id, state, progressCount = 0, progress } = row
  if (!id) return
  const working = state === 'working'
  const live = working && !!progress
  const compact = article.classList.contains('compact')
  const count = live && !compact ? progressCount - 1 : progressCount
  const before = article.querySelector(':scope > :is(.answer, .reply-preview)')
  if (previous === article) article.querySelector(':scope > .work-label')?.remove()
  if (count <= 0) {
    if (previous === article) article.querySelector('.progress')?.remove()
    if (live) {
      const heading = el('div', 'work-label')
      heading.append(el('span', 'work-text', 'Working'))
      article.insertBefore(heading, before)
    }
    return
  }
  const details = previous?.querySelector<HTMLDetailsElement>('.progress') || el('details', 'progress')
  const list = details.querySelector('.progress-list') || el('div', 'progress-list')
  if (details.parentElement !== article) {
    const summary = el('summary', working ? 'work-label' : '')
    if (working) summary.ariaDescription = compact ? 'Progress updates' : 'Earlier updates'
    const label = working ? el('span', 'work-text', 'Working') : durationLabel('durationMs' in row ? row.durationMs : null)
    summary.append(label, createElement(ChevronRight))
    details.replaceChildren(summary, list)
    article.insertBefore(details, before)
  } else if (details.open && live && list.childElementCount + 1 === count) {
    const latest = article.querySelector(':scope > .working:not(.waiting)')
    if (latest) {
      const entry = el('div', 'answer')
      entry.append(...latest.childNodes)
      list.append(entry)
    }
  }

  let request: Promise<string[]> | undefined
  async function load() {
    if (!details.open) {
      list.replaceChildren()
      return
    }
    if (list.childElementCount >= count) return
    details.ariaBusy = 'true'
    const updates = await (request ??= api('progress', { key: id })).catch(() => undefined)
    if (details.ontoggle !== load) return
    details.ariaBusy = 'false'
    if (!updates) request = undefined
    if (!details.isConnected || !details.open) return
    if (!updates) {
      if (!list.childElementCount) list.textContent = 'Couldn’t load updates. Reopen to retry.'
      return
    }
    if (!updates.length && !working) return details.remove()
    if (!list.childElementCount) list.textContent = ''
    for (const update of updates.slice(list.childElementCount, working ? count : undefined))
      list.append(markdown(update, ''))
  }
  details.ontoggle = load
  if (details.open) void load()
}
