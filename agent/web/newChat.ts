import { ArrowLeft, ChevronRight, Folder, House, createElement } from 'lucide'
import type { Destinations } from './connection'
import { newChat } from './composer'
import { button, dialog, el, projectLabel, providerBadge, sheet } from './ui'

export function pickDestination(options: Destinations, back?: () => void, folder?: string) {
  function start(provider: string, project: string) {
    dialog.close()
    newChat({ provider, project })
  }
  const title = folder ? 'New chat in ' + projectLabel(folder) : 'New chat'
  if (options.projects.length === 1) folder ??= options.projects[0]
  if (folder && options.providers.length === 1) return start(options.provider, folder)
  const providers = el('div', 'providers')
  let provider = options.provider
  for (const id of options.providers) {
    const { icon, label } = providerBadge(id)
    const choice = button(label, () => {
      if (folder) return start(id, folder)
      provider = id
      for (const item of providers.children) item.ariaPressed = String(item === choice)
    })
    choice.prepend(icon)
    if (!folder) choice.ariaPressed = String(id === provider)
    providers.append(choice)
  }
  const content = options.providers.length > 1 ? [el('h3', '', 'Provider'), providers] : []
  if (!folder) {
    const projects = el('div', 'chat-list projects')
    for (const project of options.projects) {
      const choice = button(projectLabel(project), () => start(provider, project), project === '~' ? House : Folder, true)
      if (project === options.project) choice.append(el('small', '', 'Default'))
      choice.append(createElement(ChevronRight))
      projects.append(choice)
    }
    content.push(el('h3', '', 'Project'), projects)
  }
  const header = sheet(title, ...content)
  if (back) header.prepend(button('Back to chats', back, ArrowLeft))
}
