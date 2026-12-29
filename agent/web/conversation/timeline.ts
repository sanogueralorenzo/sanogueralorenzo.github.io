import type { Card, Row } from '../chats/types'
import { markVisibleRead } from '../chats/unread'
import type { Updates } from '../chats/watch'
import { selectedSession } from '../composer/drafts'
import { $, dialog, el } from '../ui'
import { compactCard, selectedCard, showAccounts, updatePreview, type Entry } from './bubbles'
import { renderSending, showConversation } from './index'
import { message } from './messages'
import { updateProgress } from './progress'
import { followLatest, revealCard, updateScroll } from './scroll'

function sameHeading(a: Card, b: Card) {
  return a.id === b.id && a.project === b.project && a.title === b.title &&
    a.state === b.state && a.turn === b.turn && a.canStop === b.canStop
}

function feedOrder(entries: Iterable<Entry>) {
  const cards = Array.from(entries).sort(({ row: a }, { row: b }) =>
    (a.completed ?? a.created) - (b.completed ?? b.created))
  const update = ({ node }: Entry) => node.classList.contains('update')
  const end = cards.findLastIndex(update) + 1
  const earlier = cards.slice(0, end)
  const ordered = [...earlier.filter(card => !update(card)), ...earlier.filter(update), ...cards.slice(end)]
  return new Map(ordered.map(entry => [entry.row.session, entry]))
}

export function timeline(openHistory: () => void) {
  const root = $('#timeline')
  let entries = new Map<string, Entry>()
  let lastReply: string | undefined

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
    return old?.id !== row.id || old.created !== row.created || old.completed !== row.completed
  }

  function collapse(row: Card) {
    const old = entries.get(row.session)
    const same = old && old.node.classList.contains('compact') && sameHeading(old.row, row) &&
      old.row.unread === row.unread && old.row.answer === row.answer
    if (same && row.state === 'working' && old.row.progress !== row.progress) updatePreview(old.node, row)
    put(row, same ? old.node : compactCard(row))
  }

  function expand(row: Row, previous: Row | undefined, progress: boolean) {
    const old = entries.get(row.session)
    const article = old?.row.id === row.id ? old.node.querySelector('article') : null
    if (progress && article && updateProgress(article, row)) return
    const same = article && old && sameHeading(old.row, row) && previous?.text === row.text
    const node = same ? old.node : selectedCard(row, openHistory, row.text)
    const response = message(row, { previous, article: article ?? undefined })
    if (response.parentElement !== node) node.append(response)
    put(row, node)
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

  function layout(reveal: boolean) {
    const follow = $('#jump').hidden
    const cards = Array.from(entries.values())
    showAccounts(cards)
    for (const [index, { node }] of cards.entries()) {
      if (root.children[index] !== node) root.insertBefore(node, root.children[index] ?? null)
    }
    root.hidden = false
    showConversation()
    const last = cards.at(-1)
    const newest = last?.node.querySelector<HTMLElement>(':scope.current > article:has(> .answer:not(.working))')
    const selected = reveal && root.querySelector('.current')
    if (selected) revealCard(selected)
    else if (follow) followLatest(newest?.id !== lastReply ? newest : null)
    else updateScroll()
    lastReply = newest?.id
    read()
    return last?.row.session
  }

  function render(data: Partial<Updates>, current: Row | undefined, previous: Row | undefined, force: boolean) {
    const { timeline, progress } = data
    if (!force && !timeline && !data.current && !progress) return
    if (timeline?.ids) {
      const keep = new Set(timeline.ids)
      for (const [session, entry] of entries) {
        if (keep.has(entry.row.id)) continue
        entry.node.remove()
        entries.delete(session)
      }
    }
    const reorder = timeline?.rows.some(newActivity) || (data.current && current && newActivity(current))
    for (const row of timeline?.rows ?? []) collapse(row)
    if (force && !current) select()
    if (current && (data.current || progress)) expand(current, previous, !!progress)
    if (reorder) entries = feedOrder(entries.values())
    const changed = previous?.session !== current?.session
    if (force || timeline || data.current) return layout(changed || (force && !current))
    renderSending()
  }

  return { render, read, thread }
}
