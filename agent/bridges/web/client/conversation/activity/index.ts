import { Clock3, X, createElement } from 'lucide'
import { api } from '../../connection'
import type { Row } from '../../chats/types'
import { $, button, el } from '../../ui'
import { goalControls, type Goal } from './goal'
import { editQueued, syncEdit } from './queueEdit'

const panel = el('div')
panel.id = 'activity'
panel.setAttribute('role', 'group')
panel.ariaLabel = 'Goal and queued follow-ups'

export function suspendActivity(signal: AbortSignal) {
  panel.inert = true
  signal.addEventListener('abort', () => { panel.inert = false }, { once: true })
}

export type Queued = { id: string; request: string | null; text: string; editable: boolean }
export type Activity = {
  suggestions: number
  goal: Goal | null
  queue: Queued[] | null
}

function queueLine(row: Row, item: Queued) {
  const target = { session: row.session, queuedId: item.id, expectedText: item.text }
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
    const steer = button('Steer', () => api('steer', { ...target, key: row.id, turn: row.turn }), [
      ['path', { d: 'M4 19h2a8 8 0 0 0 8-8V4M8.5 9.5 14 4l5.5 5.5' }],
    ])
    steer.ariaDescription = item.text
    line.append(steer)
  }
  line.append(button('Remove queued message', () => api('removeQueued', target), X))
  return line
}

export function renderActivity(current?: Row, activity?: Activity) {
  const { goal, queue } = activity ?? {}
  if (current && queue) syncEdit?.(current.session, queue)
  const card = $('#timeline .current')
  if (!current || card?.dataset.session !== current.session || (!goal && !queue?.length)) {
    panel.remove()
    panel.replaceChildren()
    return
  }
  const goals = goal ? [goalControls(current.session, goal)] : []
  panel.replaceChildren(...goals, ...(queue ?? []).map(item => queueLine(current, item)))
  if (panel.parentElement !== card) card.append(panel)
}
