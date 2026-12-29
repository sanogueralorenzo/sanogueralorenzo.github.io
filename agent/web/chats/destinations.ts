import { ChevronRight, Folder, House, createElement } from 'lucide'
import { button, el } from '../ui'
import { projectLabel, providerBadge } from './labels'
import type { Destinations, Route } from './types'

export function destinationLabel(field: keyof Route, value: string) {
  if (field === 'provider') return providerBadge(value)
  return { icon: createElement(value === '~' ? House : Folder), label: projectLabel(value) }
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
