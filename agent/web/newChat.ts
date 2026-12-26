import { ArrowLeft, ChevronRight, Folder, House, createElement } from 'lucide'
import type { Destinations } from './connection'
import { newChat } from './composer'
import { button, dialog, el, projectLabel, providerIcon, sheet } from './ui'

export function pickDestination(options: Destinations, back?: () => void) {
  const providers = el('div', 'providers')
  const projects = el('div', 'chat-list projects')
  let provider = options.provider
  for (const id of options.providers) {
    const mark = providerIcon(id)
    const name = mark.alt
    mark.alt = mark.title = ''
    const choice = button(name, () => {
      provider = id
      for (const item of providers.children) item.ariaPressed = String(item === choice)
    })
    choice.prepend(mark)
    choice.ariaPressed = String(id === provider)
    providers.append(choice)
  }
  for (const project of options.projects) {
    const choice = button(projectLabel(project), () => {
      dialog.close()
      newChat({ provider, project })
    }, project === '~' ? House : Folder, true)
    if (project === options.project) choice.append(el('small', '', 'Default'))
    choice.append(createElement(ChevronRight))
    projects.append(choice)
  }
  const title = sheet('New chat', el('h3', '', 'Provider'), providers, el('h3', '', 'Project'), projects)
  if (back) title.prepend(button('Back to chats', back, ArrowLeft))
}
