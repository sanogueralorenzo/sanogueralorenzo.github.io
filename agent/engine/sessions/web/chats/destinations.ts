import { ChevronRight, Folder, House, createElement } from 'lucide'
import { button, dialog, el, nestedSheet } from '../ui'
import { projectLabel, providerBadge } from './labels'
import type { Destinations, Route } from './types'

export function destinationLabel(field: keyof Route, value: string) {
  if (field === 'provider') return providerBadge(value)
  return { icon: createElement(value === 'home' ? House : Folder), label: projectLabel(value) }
}

export function destinationList(options: Destinations, field: keyof Route, choose: (value: string) => unknown, more = false) {
  const list = el('div', 'chat-list destinations')
  for (const value of field === 'provider' ? options.providers : options.projects) {
    const { icon, label } = destinationLabel(field, value)
    const choice = button('', () => choose(value))
    choice.append(icon, el('span', '', label))
    if (value === options[field]) choice.append(el('small', '', 'Default'))
    if (more) choice.append(createElement(ChevronRight))
    list.append(choice)
  }
  return list
}

export function pickDestination(options: Destinations, select: (route: Route) => void, back?: () => void, folder?: string) {
  function providers(project: string, previous?: () => void) {
    function start(provider: string) {
      dialog.close()
      select({ provider, project })
    }
    if (options.providers.length === 1) return start(options.provider)
    nestedSheet('New chat in ' + projectLabel(project), previous, destinationList(options, 'provider', start))
  }

  if (folder || options.projects.length === 1) return providers(folder || options.projects[0], back)
  function projects() {
    const list = destinationList(options, 'project', project => providers(project, projects), options.providers.length > 1)
    nestedSheet('New chat', back, list)
  }
  projects()
}
