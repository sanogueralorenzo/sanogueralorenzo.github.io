import { Play, Target, X, createElement, type IconNode } from 'lucide'
import { api, type GoalAction } from '../../connection'
import { button, confirmAction, dialog, el, sheet } from '../../ui'

export type Goal = { status: string; objective: string; createdAt: number }

const pause: IconNode = [['path', { d: 'M7 3v18M17 3v18' }]]
const labels: Record<string, string> = {
  paused: 'Paused',
  blocked: 'Blocked',
  budgetLimited: 'Budget reached',
  usageLimited: 'Usage limit',
}

export function goalControls(session: string, goal: Goal) {
  const change = (action: GoalAction, text?: string) => api(action, { session, expectedGoal: goal, text })
  const active = goal.status === 'active'
  const text = active ? goal.objective : (labels[goal.status] || goal.status) + ' · ' + goal.objective
  const objective = button('', () => editGoal(goal.objective, value => change('editGoal', value)))
  objective.className = 'activity-text'
  objective.append(createElement(Target), el('span', '', text))
  objective.title = text
  objective.ariaLabel = 'Edit goal'
  objective.ariaDescription = text
  const toggle = button(
    active ? 'Pause goal' : 'Resume goal',
    () => change(active ? 'pauseGoal' : 'resumeGoal'),
    active ? pause : Play,
  )
  toggle.className = 'goal-toggle'
  const remove = button('Remove goal', () =>
    confirmAction('Remove goal', 'Codex will stop pursuing this goal. The current turn can still finish.', () => change('clearGoal')),
    X,
  )
  const row = el('div', 'goal')
  row.append(objective, toggle, remove)
  return row
}

function editGoal(text: string, save: (value: string) => Promise<unknown>) {
  const field = el('textarea')
  field.value = text
  field.rows = 5
  field.maxLength = 4000
  field.ariaLabel = 'Edit goal'
  const submit = button('Save', async () => {
    await save(field.value)
    if (field.isConnected) dialog.close()
  })
  submit.className = 'primary'
  sheet('Edit goal', field, submit)
  field.oninput = () => { submit.disabled = !field.value.trim() }
  field.onkeydown = (event) => {
    if (event.key === 'Enter' && (event.metaKey || event.ctrlKey) && !event.isComposing) {
      event.preventDefault()
      submit.click()
    }
  }
  field.focus()
}
