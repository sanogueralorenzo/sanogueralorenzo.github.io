import { Clock3, X, createElement } from 'lucide'
import { api, type Row } from '../connection'
import { $, button, el } from '../ui'
import { goalControls } from './goal'
import { editQueued } from './queueEdit'

const panel = $('#activity')

type Queued = NonNullable<Row['queue']>[number]

function queueLine(row: Row, item: Queued) {
  const target = { key: row.id, turn: row.turn, queuedId: item.id, expectedText: item.text }
  const line = el('div', 'queued')
  if ($('#queue-edit')?.dataset.queuedId === item.id) line.ariaCurrent = 'true'
  const label = item.editable
    ? button('', () => editQueued(line, target))
    : el('div')
  label.className = 'activity-text'
  label.title = item.text
  if (item.editable) {
    label.ariaLabel = 'Edit queued message'
    label.ariaDescription = label.title
  }
  label.append(createElement(Clock3), el('span', '', item.text))
  line.append(label)
  if (row.canStop) {
    const steer = button('Steer', () => api('steer', target), [
      ['path', { d: 'M4 19h2a8 8 0 0 0 8-8V4M8.5 9.5 14 4l5.5 5.5' }],
    ])
    steer.ariaDescription = item.text
    line.append(steer)
  }
  line.append(button('Remove queued message', () => api('removeQueued', target), X))
  return line
}

let previous = ''

export function renderActivity(current?: Row) {
  if (!current || (!current.goal && !current.queue?.length)) {
    if (panel.hidden) return
    panel.hidden = true
    panel.replaceChildren()
    previous = ''
    return
  }
  const { session, id, goal, turn, canStop, queue } = current
  const signature = JSON.stringify([session, id, goal, turn, canStop, queue])
  if (signature === previous) return
  previous = signature
  const lines = goal ? [goalControls(id, goal)] : []
  for (const item of queue || []) lines.push(queueLine(current, item))
  if (panel.dataset.session !== session) panel.scrollTop = 0
  panel.dataset.session = session
  panel.hidden = false
  panel.replaceChildren(...lines)
}
