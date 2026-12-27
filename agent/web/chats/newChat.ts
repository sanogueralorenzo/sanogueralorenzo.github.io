import { ArrowLeft, ChevronRight, Folder, House, createElement } from 'lucide'
import type { Destinations } from '../connection'
import { newChat } from '../composer'
import { button, dialog, el, sheet } from '../ui'
import { projectLabel, providerBadge } from './labels'

export function pickDestination(options: Destinations, back?: () => void, folder?: string) {
  function show(title: string, list: HTMLElement, previous?: () => void) {
    const header = sheet(title, list)
    if (previous) header.prepend(button('Back', previous, ArrowLeft))
  }

  function providers(project: string, previous?: () => void) {
    function start(provider: string) {
      dialog.close()
      newChat({ provider, project })
    }
    if (options.providers.length === 1) return start(options.provider)
    const list = el('div', 'chat-list destinations')
    for (const id of options.providers) {
      const { icon, label } = providerBadge(id)
      const choice = button(label, () => start(id))
      choice.prepend(icon)
      if (id === options.provider) choice.append(el('small', '', 'Default'))
      list.append(choice)
    }
    show('New chat in ' + projectLabel(project), list, previous)
  }

  if (folder || options.projects.length === 1) return providers(folder || options.projects[0], back)
  const list = el('div', 'chat-list destinations')
  function projects() {
    show('New chat', list, back)
  }
  for (const project of options.projects) {
    const choice = button(projectLabel(project), () => providers(project, projects), project === '~' ? House : Folder, true)
    if (project === options.project) choice.append(el('small', '', 'Default'))
    if (options.providers.length > 1) choice.append(createElement(ChevronRight))
    list.append(choice)
  }
  projects()
}
