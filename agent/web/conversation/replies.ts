import type { Row } from '../chats/types'
import { api } from '../connection'
import { button, el } from '../ui'
import { markdown } from './format'

export function previousReply(row: Row, prior?: Row) {
  const container = el('div', 'prior-reply')
  function show(reply: Row) {
    if (!reply.answer || reply.session !== row.session) return
    const answer = markdown(reply.answer, reply.id)
    for (const media of answer.querySelectorAll('.inline-media')) media.remove()
    if (answer.textContent.trim()) container.replaceChildren(answer)
  }
  async function load() {
    try {
      let before = row.id
      do {
        const { items, more } = await api('history', { before, limit: 1 })
        if (!container.isConnected || !items.length) return
        const previous = items[0]
        if (previous.state === 'ready') return show(previous)
        if (!more) return
        before = previous.id
      } while (container.isConnected)
    } catch {
      if (container.isConnected) container.replaceChildren(button('Retry previous reply', load))
    }
  }
  if (prior?.state === 'ready' && !prior.deferred) show(prior)
  else void load()
  return container
}
