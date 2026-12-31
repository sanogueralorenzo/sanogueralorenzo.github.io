import { activityTime, type Card, type Row } from '../chats/types'
import { age } from '../chats/shortcuts'
import { markVisibleRead } from '../chats/unread'
import type { Updates } from '../chats/watch'
import { selectedSession } from '../composer/drafts'
import { $, dialog, el } from '../ui'
import { compactCard, selectedCard, showAccounts, summary, updatePreview, type Entry } from './bubbles'
import { renderSending, showConversation } from './index'
import { message } from './messages'
import { olderChats } from './older'
import { updateProgress } from './progress'
import { bottom, revealCard, updateScroll } from './scroll'

function sameHeading(a: Card, b: Card) {
  return a.id === b.id && a.project === b.project && a.title === b.title &&
    a.state === b.state && a.turn === b.turn && a.canStop === b.canStop &&
    a.approval?.id === b.approval?.id && a.approval?.text === b.approval?.text &&
    a.created === b.created && a.completed === b.completed
}

function feedOrder(entries: Iterable<Entry>) {
  const cards = Array.from(entries).sort((a, b) => activityTime(a.row) - activityTime(b.row))
  return new Map(cards.map(entry => [entry.row.session, entry]))
}

export function timeline(openHistory: () => void) {
  const root = $('#timeline')
  const main = $('main')
  window.setInterval(() => {
    for (const time of root.querySelectorAll('time')) {
      const label = age(Date.parse(time.dateTime))
      if (time.textContent !== label) time.textContent = label
    }
  }, 60000)
  let entries = new Map<string, Entry>()
  const older = olderChats(root, () => entries)

  function thread(session?: string) {
    return session ? entries.get(session)?.row : undefined
  }

  function read() {
    if (!document.querySelector(':modal')) markVisibleRead(thread(selectedSession()))
  }
  dialog.addEventListener('close', read)
  document.addEventListener('visibilitychange', read)

  function put(row: Card, node: HTMLElement) {
    const old = entries.get(row.session)
    if (old && old.node !== node) {
      const feedback = old.node.querySelector(':scope > .swipe-feedback')
      old.node.replaceWith(node)
      if (feedback) node.append(feedback)
    }
    entries.set(row.session, { row, node })
  }

  function newActivity(row: Card) {
    const old = thread(row.session)
    return old?.id !== row.id || activityTime(old) !== activityTime(row)
  }

  function collapse(row: Card) {
    const old = entries.get(row.session)
    const same = old && old.node.classList.contains('compact') && sameHeading(old.row, row) &&
      old.row.unread === row.unread && old.row.answer === row.answer
    if (same && !row.approval && row.state === 'working' && old.row.progress !== row.progress) updatePreview(old.node, row)
    put(row, same ? old.node : compactCard(row))
  }

  function expand(row: Row, previous: Row | undefined, progress: boolean) {
    const old = entries.get(row.session)
    const article = old?.row.id === row.id ? old.node.querySelector('article') : null
    if (progress && old && article && updateProgress(article, row)) return put(summary(row), old.node)
    const same = article && old && sameHeading(old.row, row)
    const node = same ? old.node : selectedCard(row, openHistory)
    const response = message(row, { previous, article: article ?? undefined })
    if (response.parentElement !== node) node.append(response)
    put(summary(row), node)
  }

  function select() {
    const session = selectedSession()
    for (const { row, node } of entries.values()) {
      if (row.session === session) {
        const pending = selectedCard(row, openHistory)
        pending.append(el('div', 'pending'))
        put(row, pending)
      } else if (node.classList.contains('current')) collapse(row)
    }
  }

  function layout(reveal: boolean, restore?: () => void) {
    const cards = Array.from(entries.values()).filter(card => !older.locations.has(card.row.session))
    showAccounts(cards)
    for (const [index, { node }] of cards.entries()) {
      const at = root.children[older.count + index]
      if (at !== node) root.insertBefore(node, at ?? null)
    }
    root.hidden = false
    showConversation()
    const last = cards.at(-1)
    const selected = reveal && root.querySelector('.current')
    if (selected) revealCard(selected)
    else if (restore) restore()
    else bottom()
    older.check()
    read()
    return last?.row.session
  }

  function readingPosition(moving: ReadonlySet<string>) {
    if ($('#jump').hidden) return
    const top = main.getBoundingClientRect().top
    for (const node of root.querySelectorAll('.bubble')) {
      const key = node.getAttribute('data-session')!
      if (moving.has(key)) continue
      const bounds = node.getBoundingClientRect()
      if (bounds.bottom <= top) continue
      return () => {
        const anchor = entries.get(key)?.node
        if (anchor) main.scrollTop += anchor.getBoundingClientRect().top - bounds.top
        updateScroll()
      }
    }
    return updateScroll
  }

  function render(data: Partial<Updates>, current: Row | undefined, previous: Row | undefined, force: boolean) {
    const { timeline, progress } = data
    if (!force && !timeline && !data.current && !progress) return
    const arrived = current?.state === 'ready' && previous?.state === 'working'
    const reveal = current
      ? previous?.id !== current.id || (previous.deferred && !current.deferred) || (arrived && $('#jump').hidden === true)
      : force
    const moving = new Set<string>()
    for (const row of timeline?.rows ?? []) if (newActivity(row)) moving.add(row.session)
    if (data.current && current && newActivity(current)) moving.add(current.session)
    const restore = !reveal && (timeline || data.current) ? readingPosition(moving) : undefined
    if (timeline?.ids) {
      const keep = new Set(timeline.ids)
      for (const session of timeline.displaced ?? []) {
        const entry = entries.get(session)
        if (entry && !older.locations.has(session)) older.append(entry.row)
      }
      for (const [session, entry] of entries) {
        if (entry.row.id === null || keep.has(entry.row.id)) continue
        if (older.locations.has(session) && !entry.node.classList.contains('current')) continue
        older.forget(session)
        entry.node.remove()
        entries.delete(session)
      }
    }
    for (const row of timeline?.rows ?? []) {
      older.forget(row.session)
      collapse(row)
    }
    if (current) {
      const existing = entries.get(current.session)
      if (!existing || (existing.row.id && existing.row.id !== current.id)) older.forget(current.session)
    }
    if (force && !current) select()
    if (current && (data.current || progress)) expand(current, previous, !!progress)
    if (moving.size) entries = feedOrder(entries.values())
    if (force || timeline || data.current) return layout(reveal, restore)
    renderSending()
  }

  function clear() {
    older.clear()
    entries.clear()
    root.replaceChildren()
    showConversation()
  }

  return { render, read, thread, clear }
}
