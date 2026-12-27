import { Clock3, Pause, Play, Target, X, createElement } from 'lucide'
import { api, type Row, type Goal } from '../connection'
import { selectChat } from '../composer'
import { $, button, confirmAction, edit, el, threadName } from '../ui'
import { editQueued } from './queueEdit'

const panel = $('#activity')
const labels: Record<string, string> = {
  paused: 'Paused',
  blocked: 'Blocked',
  budgetLimited: 'Budget reached',
  usageLimited: 'Usage limit',
}

function goalControls(id: string, goal: Goal) {
  const change = (action: string, text?: string) => api(action, { key: id, expectedGoal: goal, text })
  const active = goal.status === 'active'
  const text = active ? goal.objective : (labels[goal.status] || goal.status) + ' · ' + goal.objective
  const objective = button('', () =>
    edit('Edit goal', goal.objective, value => change('editGoal', value), 4000),
  )
  objective.className = 'activity-text'
  objective.append(createElement(Target), el('span', '', text))
  objective.title = text
  objective.ariaLabel = 'Edit goal'
  objective.ariaDescription = text
  const toggle = button(
    active ? 'Pause goal' : 'Resume goal',
    () => change(active ? 'pauseGoal' : 'resumeGoal'),
    active ? Pause : Play,
  )
  const remove = button('Remove goal', () =>
    confirmAction('Remove goal', 'Codex will stop pursuing this goal. The current turn can still finish.', () => change('clearGoal')),
    X,
  )
  const row = el('div', 'goal')
  row.append(objective, toggle, remove)
  return row
}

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
