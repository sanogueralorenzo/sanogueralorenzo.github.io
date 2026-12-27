import type { Route, Row } from '../connection'
import { button, el } from '../ui'
import { projectLabel, providerBadge, threadName } from './labels'
import { effortName, shortModelName } from './models'

const fields = ['session', 'title', 'project', 'model', 'effort'] as const

export function threadControls(openChats: () => void, openModels: () => void) {
  const thread = el('div')
  thread.id = 'thread'
  const title = button('Chats', openChats)
  title.title = 'Chats'
  title.ariaHasPopup = 'dialog'
  thread.append(title)

  function render(current?: Row, previous?: Row, route?: Route) {
    if (current && previous && fields.every(key => current[key] === previous[key])) return
    const name = threadName(current ? current.title : 'Chats')
    title.replaceChildren(name)
    title.ariaLabel = current ? 'Chats · ' + name.textContent : 'Chats'
    thread.replaceChildren(title)
    const chat = current ?? route
    if (!chat) return

    const provider = providerBadge('session' in chat ? chat.session : chat.provider, chat.project)
    const detail = current?.model
      ? [shortModelName(current.model), effortName(current.effort)].filter(Boolean).join(' · ')
      : provider.label
    const info = current ? button('', openModels) : el('span')
    info.className = 'thread-info'
    info.append(provider.icon, el('span', '', detail))
    if (current) {
      info.ariaHasPopup = 'dialog'
      info.title = 'Chat details · ' + projectLabel(chat.project)
    }
    thread.append(info)
  }
  return { thread, title, render }
}
