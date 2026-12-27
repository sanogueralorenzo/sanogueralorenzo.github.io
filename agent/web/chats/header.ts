import type { Route, Row } from '../connection'
import { $, el, projectLabel, providerBadge, threadName } from '../ui'

const thread = $('#thread')
const fields = ['session', 'title', 'project', 'model', 'effort'] as const

function modelName(model: string) {
  if (model.startsWith('gpt-')) return model.replace(/^gpt-/, 'GPT-').replace('-codex', ' Codex')
  if (model.startsWith('claude-'))
    return model.replace(/-\d{8}$/, '').replace(/(\d)-(\d)/, '$1.$2')
      .replaceAll('-', ' ').replace(/\b[a-z]/g, c => c.toUpperCase())
  return model
}

export function renderHeader(current: Row | undefined, previous: Row | undefined, route?: Route) {
  const chat = current ?? route
  thread.hidden = !chat
  if (!chat) return thread.replaceChildren()
  if (current && previous && fields.every(key => current[key] === previous[key])) return

  const provider = providerBadge('session' in chat ? chat.session : chat.provider, false)
  const effort = current?.effort
  const detail = [
    current?.model && modelName(current.model),
    effort === 'xhigh' ? 'Extra high' : effort?.replace(/^./, c => c.toUpperCase()),
    provider.label,
    projectLabel(chat.project),
  ].filter(Boolean).join(' · ')
  const info = el('small', 'thread-info')
  info.title = detail
  info.append(provider.icon, el('span', '', detail))
  thread.replaceChildren(threadName(current ? current.title : 'New chat'), info)
}
