import type { Card, Row } from '../chats/types'
import { markVisibleRead } from '../chats/unread'
import type { Updates } from '../chats/watch'
import { selectedSession } from '../composer'
import { $, dialog, el } from '../ui'
import { compactCard, selectedCard } from './bubbles'
import { showConversation } from './index'
import { message, sameAnswer } from './messages'
import { updateProgress } from './progress'
import { followLatest, updateScroll } from './scroll'

type Entry = { row: Card; node: HTMLElement }

function sameHeading(a: Card, b: Card) {
  return a.id === b.id && a.project === b.project && a.title === b.title &&
    a.state === b.state && a.turn === b.turn && a.canStop === b.canStop
}

export function timeline() {
  const root = $('#timeline')
  const entries = new Map<string, Entry>()
  let previous: Row | undefined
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
    if (old && old.node !== node) old.node.replaceWith(node)
    entries.set(row.session, { row, node })
  }

  function collapse(row: Card) {
    const old = entries.get(row.session)
    const same = old && old.node.classList.contains('compact') && sameHeading(old.row, row) &&
      old.row.unread === row.unread && old.row.answer === row.answer
    put(row, same ? old.node : compactCard(row))
  }

  function expand(row: Row, progress: boolean) {
    const old = entries.get(row.session)
    const article = old?.row.id === row.id ? old.node.querySelector('article') : null
    if (progress && article && updateProgress(article, row)) return
    const same = article && old && sameHeading(old.row, row) && previous?.text === row.text
    const node = same ? old.node : selectedCard(row, row.text)
    const response = message(row, {
      prior: previous?.id === row.previous ? previous : undefined,
      parent: previous?.id === row.parent ? previous : undefined,
      previous: article ?? undefined,
      sameAnswer: !!article && !!previous && sameAnswer(row, previous),
    })
    if (response.parentElement !== node) node.append(response)
    put(row, node)
  }

  function select() {
    const session = selectedSession()
    for (const { row, node } of entries.values()) {
      if (row.session === session) {
        const pending = selectedCard(row)
        pending.append(el('div', 'pending'))
        put(row, pending)
      } else if (node.classList.contains('current')) collapse(row)
    }
  }

  function layout(reveal: boolean) {
    const follow = $('#jump').hidden
    const cards = Array.from(entries.values()).sort(({ row: a }, { row: b }) =>
      (a.completed ?? a.created) - (b.completed ?? b.created))
    for (const [index, { row, node }] of cards.entries()) {
      const account = node.querySelector<HTMLElement>('.project-account')
      if (account) {
        const provider = row.session.split(':')[0]
        account.hidden = !cards.some(({ row: other }) =>
          other.project === row.project && other.session.split(':')[0] !== provider)
      }
      if (root.children[index] !== node) root.insertBefore(node, root.children[index] ?? null)
    }
    root.hidden = false
    showConversation()
    const newest = cards.at(-1)?.node.querySelector<HTMLElement>(':scope.current > article:has(> .answer:not(.working))')
    if (follow) followLatest(newest?.id !== lastReply ? newest : null)
    if (reveal) root.querySelector('.current > .source')?.scrollIntoView({ block: 'nearest' })
    if (!follow || reveal) updateScroll()
    lastReply = newest?.id
    read()
  }

  function render(data: Partial<Updates>, current: Row | undefined, force: boolean) {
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
    for (const row of timeline?.rows ?? []) collapse(row)
    if (force && !current) select()
    if (current && (data.current || progress)) expand(current, !!progress)
    const changed = previous?.session !== current?.session
    previous = current
    if (force || timeline || data.current) layout(changed || (force && !current))
  }

  function clear() {
    entries.clear()
    previous = undefined
    lastReply = undefined
    root.replaceChildren()
    root.hidden = true
  }
  return { render, clear, read, thread }
}
