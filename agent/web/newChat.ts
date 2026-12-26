import { ArrowLeft, ChevronRight, Folder, House, createElement } from 'lucide'
import type { Destinations } from './connection'
import { newChat } from './composer'
import { button, dialog, el, providerIcon, sheet } from './ui'

export function pickDestination(options: Destinations, back: () => void) {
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
    const home = project === '~'
    const choice = button(home ? 'Home folder' : project, () => {
      dialog.close()
      newChat({ provider, project })
    }, home ? House : Folder, true)
    if (project === options.project) choice.append(el('small', '', 'Default'))
    choice.append(createElement(ChevronRight))
    projects.append(choice)
  }
  sheet('New conversation', providers, projects, button('Back to chats', back, ArrowLeft, true))
}
