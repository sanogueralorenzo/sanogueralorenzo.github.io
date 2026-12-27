import { ChevronUp, Clock3, Pause, Play, Target, Trash2, X, createElement } from 'lucide'
import { api, type Row, type Goal } from '../connection'
import { selectChat } from '../composer'
import { $, button, confirmAction, edit, el, threadButton } from '../ui'

const panel = $('#activity')
const details = $<HTMLDetailsElement>('#activity details')
const summary = $('#activity summary')
const tasks = $('#tasks')
const labels: Record<string, string> = {
  active: 'Goal',
  paused: 'Paused',
  blocked: 'Blocked',
  budgetLimited: 'Budget reached',
  usageLimited: 'Usage limit',
}

function goalControls(id: string, goal: Goal) {
  const change = (action: string, text?: string) => api(action, { key: id, expectedGoal: goal, text })
  const objective = button(goal.objective, () =>
    edit('Edit goal', goal.objective, value => change('editGoal', value), 4000),
  )
  objective.className = 'objective'
  objective.title = 'Edit goal'
  objective.ariaLabel = 'Edit goal'
  objective.ariaDescription = goal.objective
  const active = goal.status === 'active'
  const toggle = button(
    active ? 'Pause goal' : 'Resume goal',
    () => change(active ? 'pauseGoal' : 'resumeGoal'),
    active ? Pause : Play,
  )
  const clear = button('Clear goal', () =>
    confirmAction('Clear goal', 'Codex will stop pursuing this goal. The current turn can still finish.', () => change('clearGoal')),
    Trash2,
  )
  const row = el('div', 'goal')
  row.append(objective, toggle, clear)
  return row
}

type Queued = NonNullable<Row['queue']>[number]

function queueLine(row: Row, item: Queued, preview?: string) {
  const target = { key: row.id, turn: row.turn, queuedId: item.id, expectedText: item.text }
  const line = el('div', 'queued')
  const editable = preview === undefined && item.editable
  const label = editable
    ? button('', () => edit('Edit queued message', item.text, text => api('editQueued', { ...target, text })))
    : el('div')
  label.className = 'queue-text'
  label.title = preview ?? item.text
  if (editable) {
    label.ariaLabel = 'Edit queued message'
    label.ariaDescription = item.text
  }
  label.append(createElement(Clock3), el('span', '', label.title))
  line.append(label)
  if (row.canStop) {
    const steer = button('Steer', () => api('steer', target), [
      ['path', { d: 'M9 6h9M9 11h6M3 3v11a4 4 0 0 0 4 4h14m-3.5-3.5L21 18l-3.5 3.5' }],
    ])
    steer.className = 'steer'
    steer.ariaDescription = item.text
    line.append(steer)
  }
  line.append(button('Remove queued message', () => api('removeQueued', target), X))
  return line
}

function group(row: Row, showTitle: boolean) {
  const list = el('div', 'queue')
  if (showTitle) {
    const title = threadButton(row.session, row, () => selectChat(row))
    title.className = 'queue-title'
    list.append(title)
  }
  for (const item of row.queue || []) list.append(queueLine(row, item))
  return list
}

let previous = ''

export function renderActivity(rows: readonly Row[], current?: Row) {
  const goal = current?.goal
  const queued = rows.filter(row => row.queue?.length)
  const hidden = !goal && !queued.length
  if (hidden && panel.hidden) return
  const session = current?.session || ''
  const signature = JSON.stringify([
    session, current?.id, goal, queued.map(r => [r.id, r.turn, r.canStop, r.title, r.project, r.queue]),
  ])
  if (signature === previous) return
  previous = signature
  if (hidden || panel.dataset.session !== session) details.open = false
  panel.hidden = hidden
  panel.dataset.session = session
  tasks.replaceChildren()
  summary.replaceChildren()
  if (hidden) return panel.replaceChildren()

  const count = queued.reduce((total, row) => total + (row.queue?.length || 0), 0)
  const next = queued[0]
  const other = next?.session !== session
  const single = !goal && count === 1 && next.queue?.[0]
  if (single) {
    details.open = false
    const preview = other ? next.title + ' · ' + single.text : single.text
    return panel.replaceChildren(queueLine(next, single, preview))
  }

  if (panel.firstElementChild !== details) panel.replaceChildren(details)
  const label = goal ? labels[goal.status] || goal.status : count + ' queued'
  summary.classList.toggle('has-goal', !!goal)
  summary.append(createElement(goal ? Target : Clock3))
  if (goal && current) {
    tasks.append(goalControls(current.id, goal))
    if (goal.status === 'active') summary.append(el('span', 'activity-preview', goal.objective))
  }
  summary.append(el('span', 'activity-label', label))
  if (goal && count) {
    const total = el('span', 'queue-count', count + ' queued')
    total.prepend(createElement(Clock3))
    summary.append(total)
  }
  summary.append(createElement(ChevronUp))
  tasks.append(...queued.map(row => group(row, queued.length > 1 || other)))
}
