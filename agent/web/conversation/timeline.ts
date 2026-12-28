import { ArrowUpRight, Reply, createElement } from 'lucide'
import { identity } from '../chats/destination'
import type { Row } from '../chats/types'
import { markVisibleRead } from '../chats/unread'
import type { Updates } from '../chats/watch'
import { followIncoming, replyTo, selectChat } from '../composer'
import { inTimeline } from '../composer/drafts'
import { api } from '../connection'
import { $, button, dialog, el } from '../ui'
import { compactReplies } from './replies'
import { followLatest, updateProgress, updateScroll } from './index'
import { message } from './messages'

type Entry = {
  row: Row
  prompt: HTMLElement
  response: HTMLElement
}

function content(row: Row, body: Row) {
  const { text, quote, answer, images, steers, deferred } = body
  return { ...row, text, quote, answer, images, steers, deferred }
}

function heading(row: Row) {
  const header = el('div', 'source')
  const open = button('', () => selectChat(row.session))
  open.append(...identity(row.session, row), createElement(ArrowUpRight))
  open.title = 'Open chat · ' + open.textContent
  const reply = button('Reply', () => replyTo(row.session), Reply)
  reply.ariaDescription = open.textContent
  header.append(open, reply)
  return header
}

function swipe(node: HTMLElement, session: string) {
  node.addEventListener('touchstart', event => {
    if (event.touches.length !== 1 || !(event.target instanceof Element) ||
        event.target.closest('button, a, pre, video, audio, table, summary')) return
    const start = event.touches[0]
    node.ontouchend = end => {
      node.ontouchend = null
      const last = end.changedTouches[0]
      if (!end.touches.length && last.clientX - start.clientX > 60 &&
          Math.abs(last.clientY - start.clientY) < 32 && getSelection()?.isCollapsed) replyTo(session)
    }
  }, { passive: true })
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
    if (document.hidden || dialog.open || !inTimeline()) return
    const bounds = main.getBoundingClientRect()
    let incoming: Row | undefined
    for (const { row, response } of entries.values()) {
      if (row.deferred) continue
      const rect = response.getBoundingClientRect()
      if (rect.bottom <= bounds.top || rect.top >= bounds.bottom) continue
      if (latest.get(row.session) === row.id) markVisibleRead(row)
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
    const prompt = old?.prompt ?? el('div', 'outgoing')
    const same = old && old.row.state === row.state && old.row.answer === row.answer &&
      old.row.progress === row.progress
    if (same && old.row.state === 'ready' && old.row.title === row.title &&
        old.row.project === row.project && old.row.recovery?.id === row.recovery?.id &&
        old.row.progressCount === row.progressCount && old.row.deferred === row.deferred) {
      old.row = row
      return
    }
    const response = message(row, entries.get(row.parent)?.row, old?.response, same, prompt)
    if (!row.deferred) prompt.replaceChildren(...response.querySelectorAll(':scope > .bubble'))
    response.prepend(heading(row))
    swipe(response, row.session)
    if (old) {
      nearby.unobserve(old.response)
      old.response.replaceWith(response)
    } else swipe(prompt, row.session)
    const entry = { row, prompt, response }
    entries.set(row.id, entry)
    if (row.deferred) {
      const loading = el('div', 'pending')
      loading.ariaBusy = 'true'
      response.append(loading)
      nearby.observe(response)
    }
  }

  function progress(id: string, text: string | null, count: number) {
    const entry = entries.get(id)
    if (!entry) return
    const row = { ...entry.row, progress: text, progressCount: count }
    if (updateProgress(entry.response, row)) entry.row = row
    else put(row)
  }

  function layout() {
    const follow = $('#jump').hidden
    const parts = Array.from(entries.values()).flatMap(({ row, prompt, response }) => [
      { time: row.created, node: prompt },
      { time: row.completed ?? row.created, node: response },
    ]).sort((a, b) => a.time - b.time)
    for (const [index, { node }] of parts.entries()) {
      if (root.children[index] !== node) root.insertBefore(node, root.children[index] ?? null)
    }
    compactReplies(root)
    $('#empty').hidden = !!entries.size
    $('#conversation').hidden = !entries.size
    const newest = root.querySelector<HTMLElement>('article:last-child:has(> .answer:not(.working))')
    if (follow) followLatest(newest?.id !== lastReply ? newest : null)
    else updateScroll()
    lastReply = newest?.id
    schedule()
  }

  function render(data: Partial<Updates>, current?: Row) {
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
        entry.prompt.remove()
        entry.response.remove()
        entries.delete(id)
      }
    }
    if (!timeline && !data.current && !data.progress) return
    root.hidden = false
    for (const row of timeline?.rows ?? []) put(row)
    for (const { id, text, count } of timeline?.progress ?? []) progress(id, text, count)
    if (current && data.progress) progress(current.id, data.progress.text, data.progress.count)
    if (current && (timeline?.ids?.includes(current.id) || (data.current && entries.has(current.id)))) put(current)
    if (timeline?.ids || timeline?.rows.length || data.current) layout()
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
