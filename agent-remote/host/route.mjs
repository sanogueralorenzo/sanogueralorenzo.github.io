import { commandFor, defaultProvider, projectFor, roots, workspace } from './config.mjs'

export function route({ action, key, provider, text, shared, project }, providers) {
  let question = text?.trim()
  if (!question || question.length > 32000) throw Error('Enter a message up to 32,000 characters.')
  if (action === 'queue' && !key) throw Error('Choose a thread to queue a message.')
  if (key) {
    if (project !== undefined) throw Error('Choose a project or a thread.')
    provider = key.split(':')[0]
  } else if (project !== undefined) {
    if (!roots.has(project)) throw Error('Project unavailable. Refresh and try again.')
  } else {
    const command = commandFor(question)
    provider = command?.provider ?? provider ?? defaultProvider
    question = command?.question ?? question
    project = projectFor(question.replace(/https?:\/\/\S+/gi, ' ')) ?? workspace
  }
  const api = providers[provider]
  if (!api?.send) throw Error('Agent unavailable on host: ' + provider)
  if (shared && !api.queue) throw Error('Sharing requires Codex.')
  if (api.goal && /^\/goal(?:\s|$)/.test(question)) {
    if (shared) throw Error('Send the attachment separately from the goal.')
    const text = question.slice(5).trim()
    const action = !text || text === 'edit' ? 'showGoal'
      : ['pause', 'resume', 'clear'].includes(text) ? text + 'Goal' : 'setGoal'
    if (!key && action !== 'setGoal') throw Error('Open a conversation or type /goal followed by an objective.')
    if (text.length > 4000) throw Error('Enter a goal up to 4,000 characters.')
    return { api, provider, project, question, goal: { action, text } }
  }
  return { api, provider, question, project }
}
