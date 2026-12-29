import { ArrowLeft, Folder, SquarePen } from 'lucide'
import type { Chats, Destinations, Route, Row } from './types'
import { allChats, changeProject, newChat } from '../composer'
import { currentDraft } from '../composer/drafts'
import { $, button, dialog, icon, nestedSheet, toast } from '../ui'
import { destinationList } from './destinations'
import { projectLabel, providerBadge } from './labels'

export function newChatControls(read: () => Chats) {
  const choose = $('#choose-project')
  const back = $('#back-to-chats')
  function chooseProject() {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    pickDestination(destinations, currentDraft().message.route ? changeProject : newChat)
  }
  function start() {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    const { provider, project } = destinations
    newChat({ provider, project })
  }

  choose.onclick = chooseProject
  icon(back, 'All chats', ArrowLeft)
  back.onclick = allChats
  const create = button('New chat', start, SquarePen, true)
  const change = button('Change', chooseProject, Folder, true)
  change.ariaLabel = change.title = 'Change project or provider'

  function render(current?: Row, destinations?: Destinations) {
    const { route } = currentDraft().message
    back.hidden = !route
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
