import { Clock3, X, createElement } from 'lucide'
import { api, type Row } from '../connection'
import { selectChat } from '../composer'
import { $, button, el } from '../ui'
import { threadName } from '../chats/labels'
import { goalControls } from './goal'
import { editQueued } from './queueEdit'

const panel = $('#activity')

type Queued = NonNullable<Row['queue']>[number]

function queueLine(row: Row, item: Queued, other: boolean) {
  const target = { key: row.id, turn: row.turn, queuedId: item.id, expectedText: item.text }
  const line = el('div', 'queued')
  if ($('#queue-edit')?.dataset.queuedId === item.id) line.ariaCurrent = 'true'
  if (other) {
    const source = button('', () => selectChat(row))
    source.className = 'queue-source'
    source.append(threadName(row.title))
    line.append(source)
  }
  const label = item.editable
    ? button('', () => editQueued(line, target))
    : el('div')
  label.className = 'activity-text'
  label.title = item.text
  if (item.editable) {
    label.ariaLabel = 'Edit queued message'
    label.ariaDescription = label.title
  }
  if (!other) label.append(createElement(Clock3))
  label.append(el('span', '', item.text))
  line.append(label)
  if (row.canStop) {
    const steer = button('Steer', () => api('steer', target), [
      ['path', { d: 'M4 19h2a8 8 0 0 0 8-8V4M8.5 9.5 14 4l5.5 5.5' }],
    ])
    steer.className = 'steer'
    steer.ariaDescription = item.text
    line.append(steer)
  }
  line.append(button('Remove queued message', () => api('removeQueued', target), X))
  return line
}

let previous = ''

export function renderActivity(rows: readonly Row[], current?: Row) {
  const goal = current?.goal
  const queued = rows.filter(row => row.queue?.length)
  if (!goal && !queued.length && panel.hidden) return
  const session = current?.session || ''
  const signature = JSON.stringify([
    session, current?.id, goal, queued.map(r => [r.id, r.session, r.turn, r.canStop, r.title, r.queue]),
  ])
  if (signature === previous) return
  previous = signature
  const lines = current && goal ? [goalControls(current.id, goal)] : []
  for (const row of queued) {
    for (const item of row.queue || []) lines.push(queueLine(row, item, row.session !== session))
  }
  if (panel.dataset.session !== session) panel.scrollTop = 0
  panel.dataset.session = session
  panel.hidden = !lines.length
  panel.replaceChildren(...lines)
}
