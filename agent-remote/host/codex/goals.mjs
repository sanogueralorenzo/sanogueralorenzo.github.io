const goalLimit = 4000

export function sameGoal(a, b) {
  return a?.createdAt === b?.createdAt && a?.status === b?.status && a?.objective === b?.objective
}

function objective(text) {
  if (!text?.trim() || text.length > goalLimit) throw Error('Enter a goal up to 4,000 characters.')
  return text.trim()
}

export function goalCommand(question, { key, shared, expectedGoal }) {
  if (!/^\/goal(?:\s|$)/.test(question)) return
  if (shared) throw Error('Send the attachment separately from the goal.')
  const text = question.slice(5).trim()
  if (text && !['edit', 'pause', 'resume', 'clear'].includes(text)) {
    return { action: 'setGoal', text: objective(text), expectedGoal }
  }
  if (!key) throw Error('Open a conversation or type /goal followed by an objective.')
  if (!text || text === 'edit') return { action: 'showGoal' }
  return { action: text + 'Goal', expectedGoal }
}

export function goalChange(current, { action, expectedGoal, text }) {
  if (!sameGoal(current, expectedGoal)) throw Error('The goal changed. Review it and try again.')
  if (action === 'setGoal') return { objective: objective(text), status: 'active' }
  if (!current) throw Error('No goal is set for this conversation.')
  if (action === 'clearGoal') return null
  if (action === 'editGoal' && current.status !== 'complete') return { objective: objective(text) }
  if (action === 'pauseGoal' && current.status === 'active') return { status: 'paused' }
  if (action === 'resumeGoal' && ['paused', 'blocked', 'usageLimited', 'budgetLimited'].includes(current.status)) {
    return { status: 'active' }
  }
  throw Error('This goal action is unavailable.')
}
