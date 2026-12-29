import { ArrowLeft, ChevronRight, Folder, House, SquarePen, createElement } from 'lucide'
import type { Chats, Destinations, Route, Row } from './types'
import { allChats, changeProject, newChat, newChatRoute } from '../composer'
import { $, button, dialog, el, icon, sheet, toast } from '../ui'
import { projectLabel, providerBadge } from './labels'

export function newChatControls(read: () => Chats) {
  const choose = $('#choose-project')
  const quick = $('#new-chat')
  const back = $('#back-to-chats')
  function chooseProject() {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    pickDestination(destinations, newChatRoute() ? changeProject : newChat)
  }
  function start() {
    const { current } = read()
    if (!current || (!current.configuredProject && current.project !== '~')) return chooseProject()
    newChat({ provider: current.session.split(':')[0], project: current.project })
  }

  choose.onclick = chooseProject
  icon(quick, 'New chat', SquarePen)
  quick.onclick = start
  icon(back, 'All chats', ArrowLeft)
  back.onclick = allChats
  const create = button('New chat', start, SquarePen, true)
  const change = button('Change', chooseProject, Folder, true)
  change.ariaLabel = change.title = 'Change project or provider'

  function render(current?: Row, route?: Route, destinations?: Destinations, focused = false) {
    quick.hidden = !current
    back.hidden = !route && !focused
    change.hidden = !route
    create.hidden = !!route
    choose.hidden = !!current || !destinations
    if (choose.hidden) return
    if (route) {
      const { icon: logo, label } = providerBadge(route.provider)
      choose.replaceChildren(logo, projectLabel(route.project) + ' · ' + label)
      choose.ariaLabel = choose.title = 'Change project or provider · ' + choose.textContent
    } else {
      icon(choose, 'Choose a project', Folder)
      choose.append('Choose a project')
    }
  }
  return { create, change, render }
}

export function pickDestination(options: Destinations, select: (route: Route) => void, back?: () => void, folder?: string) {
  function show(title: string, list: HTMLElement, previous?: () => void) {
    const header = sheet(title, list)
    if (previous) header.prepend(button('Back', previous, ArrowLeft))
  }

  function providers(project: string, previous?: () => void) {
    function start(provider: string) {
      dialog.close()
      select({ provider, project })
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
