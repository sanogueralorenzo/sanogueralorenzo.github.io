import { Clock3, createElement, X } from 'lucide'
import { api, type Row } from '../connection'
import { selectChat } from '../composer'
import { $, button, edit, el, threadButton } from '../ui'

const panel = $('#queues')
let previous = ''

function group(row: Row, showTitle: boolean) {
  const list = el('div', 'queue')
  if (showTitle) {
    const title = threadButton(row.session, row, () => selectChat(row))
    title.className = 'queue-title'
    list.append(title)
  }
  for (const item of row.queue || []) {
    const target = { key: row.id, turn: row.turn, queuedId: item.id, expectedText: item.text }
    const line = el('div', 'queued')
    const label = item.editable
      ? button('', () => edit('Edit queued message', item.text, (text) => api('editQueued', { ...target, text })))
      : el('div')
    label.className = 'queue-text'
    label.title = item.text
    if (item.editable) label.setAttribute('aria-label', 'Edit queued message')
    label.append(createElement(Clock3), el('span', '', item.text))
    line.append(label)
    if (row.canStop) line.append(button('Steer', () => api('steer', target)))
    line.append(button('Remove queued message', () => api('removeQueued', target), X))
    list.append(line)
  }
  return list
}

export function renderQueues(rows: readonly Row[], current?: Row) {
  const queued = rows.filter((row) => row.queue?.length)
  if (!queued.length && !previous) return
  const showTitle = queued.length > 1 || queued[0]?.session !== current?.session
  const signature = queued.length
    ? JSON.stringify(queued.map((r) => [r.id, r.turn, r.canStop, showTitle && r.title, r.project, r.queue]))
    : ''
  if (signature === previous) return
  const follow = panel.scrollHeight - panel.scrollTop <= panel.clientHeight + 1
  previous = signature
  panel.replaceChildren(...queued.map((row) => group(row, showTitle)))
  if (follow) panel.scrollTop = panel.scrollHeight
}
