import { ChevronUp, createElement } from 'lucide'
import type { Route, Row } from '../connection'
import { $, button, el, projectLabel, providerBadge, threadName } from '../ui'
import { effortName, modelName } from './models'

const thread = $('#thread')
const fields = ['session', 'title', 'project', 'model', 'effort'] as const

export function renderThread(current: Row | undefined, previous: Row | undefined, route: Route | undefined,
  openChats: () => void, openModels: () => void) {
  const chat = current ?? route
  thread.hidden = !chat
  if (!chat) return thread.replaceChildren()
  if (current && previous && fields.every(key => current[key] === previous[key])) return

  const title = button('', openChats)
  title.append(threadName(current ? current.title : 'New chat'))
  title.ariaHasPopup = 'dialog'
  title.ariaLabel = 'Chats · ' + title.textContent
  const provider = providerBadge('session' in chat ? chat.session : chat.provider, false)
  const detail = current?.model
    ? [modelName(current.model), effortName(current.effort)]
    : [provider.label, projectLabel(chat.project)]
  const info = current ? button('', openModels) : el('span')
  info.className = 'thread-info'
  info.append(provider.icon, el('span', '', detail.filter(Boolean).join(' · ')))
  if (current) {
    info.ariaHasPopup = 'dialog'
    info.title = 'Chat details · ' + projectLabel(chat.project)
    info.append(createElement(ChevronUp))
  }
  thread.replaceChildren(title, info)
}
