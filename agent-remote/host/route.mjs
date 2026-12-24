import { commandFor, defaultProvider, projectFor, roots, workspace } from './config.mjs'
import { goalCommand } from './codex/goals.mjs'

function destination({ action, key, provider, text, project }) {
  const message = text?.trim()
  if (!message || message.length > 32000) throw Error('Enter a message up to 32,000 characters.')
  if (action === 'queue' && !key) throw Error('Choose a thread to queue a message.')
  if (key) {
    if (project !== undefined) throw Error('Choose a project or a thread.')
    return { provider: key.split(':')[0], question: message }
  }
  if (project !== undefined) {
    if (!roots.has(project)) throw Error('Project unavailable. Refresh and try again.')
    return { provider, project, question: message }
  }

  const command = commandFor(message)
  const question = command?.question ?? message
  return {
    provider: command?.provider ?? provider ?? defaultProvider,
    project: projectFor(question.replace(/https?:\/\/\S+/gi, ' ')) ?? workspace,
    question
  }
}

export function route(input, providers) {
  const target = destination(input)
  const api = providers[target.provider]
  if (!api?.send) throw Error('Agent unavailable on host: ' + target.provider)
  if (input.shared && !api.queue) throw Error('Sharing requires Codex.')
  const goal = api.goal ? goalCommand(target.question, input) : undefined
  return { ...target, api, goal }
}
