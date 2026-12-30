import { ChevronRight, createElement } from 'lucide'
import { api } from '../connection'
import type { ProgressUpdate, Row } from '../chats/types'
import { el } from '../ui'
import { markdown } from './format'
import { toolLabel } from './tools'

export type Progress = { id: string; text: Row['progress']; count: number }

export function withProgress(row: Row, update: Progress): Row {
  return { ...row, progress: update.text, progressCount: update.count }
}

function renderUpdate(update: ProgressUpdate) {
  if (typeof update === 'string') return markdown(update, '')
  const entry = el('div', 'answer')
  entry.append(toolLabel(update))
  return entry
}

export function workingReply(progress: Row['progress'], body = el('div', 'answer working')) {
  if (progress) body.replaceChildren(...renderUpdate(progress).childNodes)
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

export function appendProgress(article: HTMLElement, { id, state, durationMs, progressCount, progress }: Row, previous?: HTMLElement) {
  const working = state === 'working'
  const live = working && !!progress
  const count = live ? progressCount - 1 : progressCount
  if (previous === article) article.querySelector(':scope > .work-label')?.remove()
  if (count <= 0) {
    if (previous === article) article.querySelector('.progress')?.remove()
    if (live) {
      const heading = el('div', 'work-label')
      heading.append(el('span', 'work-text', 'Working'))
      article.insertBefore(heading, article.querySelector(':scope > .answer'))
    }
    return
  }
  const details = previous?.querySelector<HTMLDetailsElement>('.progress') || el('details', 'progress')
  const list = details.querySelector('.progress-list') || el('div', 'progress-list')
  if (details.parentElement !== article) {
    const summary = el('summary', live ? 'work-label' : '')
    if (working) summary.ariaDescription = 'Earlier updates'
    summary.append(live ? el('span', 'work-text', 'Working') : durationLabel(durationMs), createElement(ChevronRight))
    details.replaceChildren(summary, list)
    article.insertBefore(details, article.querySelector(':scope > .answer'))
  } else if (details.open && live && list.childElementCount + 1 === count) {
    const latest = article.querySelector(':scope > .working:not(.waiting)')
    if (latest) {
      const entry = el('div', 'answer')
      entry.append(...latest.childNodes)
      list.append(entry)
    }
  }

  let request: Promise<ProgressUpdate[]> | undefined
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
    if (!list.childElementCount) list.textContent = updates.length ? '' : 'No updates available.'
    for (const update of updates.slice(list.childElementCount, working ? count : undefined))
      list.append(renderUpdate(update))
  }
  details.ontoggle = load
  if (details.open) void load()
}
