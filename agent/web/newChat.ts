import { ArrowLeft, ChevronRight, Folder, House, createElement } from 'lucide'
import type { Destinations } from './connection'
import { newChat } from './composer'
import { button, dialog, el, projectLabel, providerIcon, sheet } from './ui'

export function pickDestination(options: Destinations, back?: () => void, folder?: string) {
  function start(provider: string, project: string) {
    dialog.close()
    newChat({ provider, project })
  }
  if (folder && options.providers.length === 1) return start(options.provider, folder)
  const providers = el('div', 'providers')
  let provider = options.provider
  for (const id of options.providers) {
    const mark = providerIcon(id)
    const name = mark.alt
    mark.alt = mark.title = ''
    const choice = button(name, () => {
      if (folder) return start(id, folder)
      provider = id
      for (const item of providers.children) item.ariaPressed = String(item === choice)
    })
    choice.prepend(mark)
    if (!folder) choice.ariaPressed = String(id === provider)
    providers.append(choice)
  }
  const content = [el('h3', '', 'Provider'), providers]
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
  const title = sheet(folder ? 'New chat in ' + projectLabel(folder) : 'New chat', ...content)
  if (back) title.prepend(button('Back to chats', back, ArrowLeft))
}
