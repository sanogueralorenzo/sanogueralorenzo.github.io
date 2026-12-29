import type { Row } from '../chats/types'
import { markVisibleRead } from '../chats/unread'
import type { Updates } from '../chats/watch'
import { followIncoming } from '../composer'
import { inTimeline } from '../composer/drafts'
import { api } from '../connection'
import { $, button, dialog, el } from '../ui'
import { showConversation } from './index'
import { followLatest, updateScroll } from './scroll'
import { updateProgress, withProgress, type Progress } from './progress'
import { message, sameAnswer } from './messages'
import { groupTurns, type Entry } from './bubbles'

function content(row: Row, body: Row) {
  const { text, quote, answer, file, uploadExtension, images, steers, deferred } = body
  return { ...row, text, quote, answer, file, uploadExtension, images, steers, deferred }
}

export function timeline() {
  const root = $('#timeline')
  const main = $('main')
  const entries = new Map<string, Entry>()
  const latest = new Map<string, string>()
  let frame = 0
  let lastReply: string | undefined

  function visible() {
    frame = 0
    if (document.hidden || document.querySelector(':modal') || !inTimeline()) return
    const bounds = main.getBoundingClientRect()
    let incoming: Row | undefined
    for (const { row, response, header } of entries.values()) {
      if (row.deferred) continue
      const collapsed = response.closest('.earlier-turns:not([open])')
      const rect = (collapsed?.nextElementSibling ?? response).getBoundingClientRect()
      if (!rect.height || rect.bottom <= bounds.top || rect.top >= bounds.bottom) continue
      if (!collapsed && latest.get(row.session) === row.id &&
          !response.querySelector(':scope > .reply-preview[aria-expanded=false]')) {
        markVisibleRead(row)
        const unread = header?.querySelector<HTMLElement>('.card-status:not(.busy, [hidden])')
        if (unread) unread.hidden = true
      }
      if (row.state === 'ready' && (row.answer || row.images.includes('generated')) &&
          (!incoming || (row.completed ?? row.created) > (incoming.completed ?? incoming.created))) incoming = row
    }
    if (incoming) followIncoming(incoming.session)
  }
  function schedule() {
    if (!frame && inTimeline()) frame = requestAnimationFrame(visible)
  }
  main.addEventListener('scroll', schedule, { passive: true })
  root.addEventListener('toggle', schedule, true)
  root.addEventListener('click', event => {
    if (event.target instanceof Element && event.target.closest('.reply-preview')) {
      updateScroll()
      schedule()
    }
  })
  dialog.addEventListener('close', schedule)
  document.addEventListener('visibilitychange', schedule)
  new ResizeObserver(schedule).observe(main)

  async function load(entry: Entry) {
    const { id } = entry.row
    try {
      const data = await api('message', { key: id })
      if (entries.get(id) !== entry || !entry.row.deferred) return
      put(content(entry.row, data))
      layout()
    } catch {
      if (entries.get(id) !== entry || !entry.row.deferred) return
      entry.response.lastElementChild?.replaceWith(button('Retry loading message', () => load(entry)))
    }
  }

  const nearby = new IntersectionObserver(changes => {
    for (const { target, isIntersecting } of changes) {
      if (!isIntersecting) continue
      nearby.unobserve(target)
      const entry = entries.get(target.id.slice(2))
      if (entry?.response === target && entry.row.deferred) void load(entry)
    }
  }, { root: main, rootMargin: '500px' })

  function put(row: Row) {
    const old = entries.get(row.id)
    if (old && row.deferred && old.row.state === 'ready') {
      row = content(row, old.row)
      if (row.deferred) {
        old.row = row
        return
      }
    }
    const same = old && sameAnswer(row, old.row)
    if (same && old.row.state === 'ready' && old.row.title === row.title &&
        old.row.project === row.project && old.row.recovery?.id === row.recovery?.id &&
        old.row.progressCount === row.progressCount && old.row.deferred === row.deferred) {
      old.row = row
      return
    }
    const response = message(row, {
      parent: entries.get(row.parent)?.row,
      prior: row.previous ? entries.get(row.previous)?.row : undefined,
      previous: old?.response,
      sameAnswer: same,
    })
    if (old?.row.deferred) nearby.unobserve(response)
    const entry = { row, response }
    entries.set(row.id, entry)
    if (row.deferred) {
      const loading = el('div', 'pending')
      loading.ariaBusy = 'true'
      response.append(loading)
      nearby.observe(response)
    }
  }

  function progress(update: Progress) {
    const entry = entries.get(update.id)
    if (!entry) return
    const row = withProgress(entry.row, update)
    if (updateProgress(entry.response, row)) entry.row = row
    else put(row)
  }

  function layout() {
    const follow = $('#jump').hidden
    const turns = Array.from(entries.values()).sort(({ row: a }, { row: b }) =>
      (a.completed ?? a.created) - (b.completed ?? b.created))
    groupTurns(root, turns, latest)
    showConversation()
    const last = turns.at(-1)?.response
    const newest = last?.matches('.current > article:has(> .answer:not(.working))') ? last : null
    if (follow) followLatest(newest?.id !== lastReply ? newest : null)
    else updateScroll()
    lastReply = newest?.id
    schedule()
  }

  function render(data: Partial<Updates>, current: Row | undefined, force: boolean) {
    const timeline = data.timeline
    if (data.recent) {
      latest.clear()
      for (const row of data.recent) latest.set(row.session, row.id)
    }
    if (timeline?.ids) {
      const keep = new Set(timeline.ids)
      for (const [id, entry] of entries) {
        if (keep.has(id)) continue
        nearby.unobserve(entry.response)
        entry.response.remove()
        entries.delete(id)
      }
    }
    if (!(force && entries.size) && !timeline && !data.current && !data.progress && !data.recent) return
    root.hidden = false
    for (const row of timeline?.rows ?? []) put(row)
    for (const update of timeline?.progress ?? []) progress(update)
    if (data.progress) progress(data.progress)
    if (current && (timeline?.ids?.includes(current.id) || (data.current && entries.has(current.id)))) put(current)
    if (force || timeline?.ids || timeline?.rows.length || data.current || data.recent) layout()
  }
  function clear() {
    nearby.disconnect()
    entries.clear()
    latest.clear()
    lastReply = undefined
    root.replaceChildren()
    root.hidden = true
  }
  function thread(session?: string) {
    const id = session && latest.get(session)
    return id ? entries.get(id)?.row : undefined
  }
  return { render, clear, schedule, thread }
}
