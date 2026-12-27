import { ChevronUp, Clock3, Pause, Play, Target, Trash2, X, createElement } from 'lucide'
import { api, type Row, type Goal } from '../connection'
import { selectChat } from '../composer'
import { $, button, confirmAction, edit, el, threadButton } from '../ui'

const panel = $<HTMLDetailsElement>('#activity')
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
    if (item.editable) {
      label.ariaLabel = 'Edit queued message'
      label.ariaDescription = item.text
    }
    label.append(createElement(Clock3), el('span', '', item.text))
    line.append(label)
    if (row.canStop) line.append(button('Steer', () => api('steer', target)))
    line.append(button('Remove queued message', () => api('removeQueued', target), X))
    list.append(line)
  }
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
  if (hidden || panel.dataset.session !== session) panel.open = false
  panel.hidden = hidden
  panel.dataset.session = session
  tasks.replaceChildren()
  summary.replaceChildren()
  if (hidden) return

  const count = queued.reduce((total, row) => total + (row.queue?.length || 0), 0)
  const next = current?.queue?.length ? current : queued[0]
  const other = next && next.session !== session
  const message = next?.queue?.[0]?.text
  const preview = goal ? goal.status === 'active' && goal.objective
    : other ? next.title + ' · ' + message : message
  const label = goal ? labels[goal.status] || goal.status : count + ' queued'
  summary.classList.toggle('has-goal', !!goal)
  summary.append(createElement(goal ? Target : Clock3))
  if (goal && current) tasks.append(goalControls(current.id, goal))
  if (preview) summary.append(el('span', 'activity-preview', preview))
  summary.append(el('span', 'activity-label', label))
  if (count && (goal || count > 1)) {
    const total = el('span', 'queue-count', count + ' queued')
    if (goal) total.prepend(createElement(Clock3))
    summary.append(total)
  }
  summary.append(createElement(ChevronUp))
  tasks.append(...queued.map(row => group(row, queued.length > 1 || other)))
}
