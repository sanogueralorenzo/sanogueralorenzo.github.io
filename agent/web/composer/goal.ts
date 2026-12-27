import { ChevronDown, Pause, Play, Target, Trash2, createElement } from 'lucide'
import { api, type Row } from '../connection'
import { $, button, confirmAction, edit, el, icon } from '../ui'

const panel = $('#goal')
const labels: Record<string, string> = {
  active: 'Goal',
  paused: 'Paused',
  blocked: 'Blocked',
  budgetLimited: 'Budget reached',
  usageLimited: 'Usage limit',
}
let previous = ''

export function renderGoal(row?: Row) {
  const goal = row?.goal
  const signature = goal && row ? JSON.stringify([row.id, goal]) : ''
  if (signature === previous) return
  previous = signature
  panel.replaceChildren()
  if (!goal || !row) return
  const change = (action: string, text?: string) =>
    api(action, { key: row.id, expectedGoal: goal, text })
  const objective = button('', () =>
    edit('Edit goal', goal.objective, (value) => change('editGoal', value), 4000),
  )
  objective.className = 'objective'
  objective.title = 'Edit goal'
  objective.setAttribute('aria-label', 'Edit goal')
  const description = el('span', '', goal.objective)
  description.id = 'objective'
  objective.setAttribute('aria-describedby', description.id)
  objective.append(createElement(Target), el('strong', '', labels[goal.status] || goal.status), description)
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
  const expand = button('Expand goal', () => {
    const open = expand.ariaExpanded !== 'true'
    expand.ariaExpanded = String(open)
    icon(expand, open ? 'Collapse goal' : 'Expand goal', ChevronDown)
    clear.hidden = !open
  }, ChevronDown)
  expand.ariaExpanded = 'false'
  clear.hidden = true
  const actions = el('div', 'goal-actions')
  actions.append(toggle, clear, expand)
  panel.append(objective, actions)
}
