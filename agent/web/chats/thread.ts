import { ChevronUp, createElement } from 'lucide'
import type { Route, Row } from '../connection'
import { button, el, projectLabel, providerBadge, threadName } from '../ui'
import { effortName, shortModelName } from './models'

const fields = ['session', 'title', 'project', 'model', 'effort'] as const

export function threadControls(openChats: () => void, openModels: () => void) {
  const thread = el('div')
  thread.id = 'thread'
  const title = button('Chats', openChats)
  title.autofocus = true
  title.title = 'Chats'
  title.ariaHasPopup = 'dialog'
  const chevron = createElement(ChevronUp)
  title.append(chevron)
  thread.append(title)

  function render(current?: Row, previous?: Row, route?: Route) {
    if (current && previous && fields.every(key => current[key] === previous[key])) return
    const name = threadName(current ? current.title : 'Chats')
    title.replaceChildren(name, chevron)
    title.ariaLabel = current ? 'Chats · ' + name.textContent : 'Chats'
    thread.replaceChildren(title)
    const chat = current ?? route
    if (!chat) return

    const provider = providerBadge('session' in chat ? chat.session : chat.provider, false)
    const detail = current?.model
      ? [shortModelName(current.model), effortName(current.effort)]
      : [provider.label, projectLabel(chat.project)]
    const info = current ? button('', openModels) : el('span')
    info.className = 'thread-info'
    info.append(provider.icon, el('span', '', detail.filter(Boolean).join(' · ')))
    if (current) {
      info.ariaHasPopup = 'dialog'
      info.title = 'Chat details · ' + projectLabel(chat.project)
      info.append(createElement(ChevronUp))
    }
    thread.append(info)
  }
  return { thread, title, render }
}
