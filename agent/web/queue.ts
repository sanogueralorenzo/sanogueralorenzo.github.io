import { ArrowUp, Pencil, X } from 'lucide'
import { api, type Row } from './connection'
import { selectChat } from './composer'
import { threadButton } from './pins'
import { $, button, edit, el } from './ui'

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
    const label = el('span', '', item.text)
    label.title = item.text
    line.append(label)
    if (item.editable)
      line.append(
        button(
          'Edit queued message',
          () =>
            edit('Edit queued message', item.text, (text) =>
              api('editQueued', { ...target, text }),
            ),
          Pencil,
        ),
      )
    if (row.canStop) line.append(button('Steer', () => api('steer', target), ArrowUp))
    line.append(button('Remove queued message', () => api('removeQueued', target), X))
    list.append(line)
  }
  return list
}

export function renderQueues(rows: Row[], current?: Row) {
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
