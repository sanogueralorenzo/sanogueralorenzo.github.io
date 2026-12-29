import { ChevronDown } from 'lucide'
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

function preview(node: Node): string {
  if (!(node instanceof Element)) return node.textContent || ''
  if (node.matches('.inline-media, .language')) return ''
  if (!node.querySelector('.inline-media, .language')) return node.textContent
  return Array.from(node.childNodes, preview).join('')
}

export function previewReply(article: HTMLElement, current: boolean, previous: boolean) {
  const existing = article.querySelector(':scope > .reply-preview')
  if (current) return existing?.remove()
  if (existing) return
  const answer = article.querySelector(':scope > .answer:not(.working)')
  if (!answer) return
  const text = Array.from(answer.childNodes, node => preview(node).trim()).filter(Boolean).join(' ')
  if (!text && !(previous && answer.querySelector('.inline-media'))) return
  const container = el('div', 'reply-preview')
  const label = text ? 'Expand reply' : 'Show media'
  const toggle = button(label, () => {
    const expand = toggle.ariaExpanded !== 'true'
    toggle.ariaExpanded = String(expand)
    toggle.ariaLabel = toggle.title = expand ? 'Show less' : label
    caption.textContent = expand ? 'Show less' : text ? '' : label
  }, ChevronDown)
  toggle.ariaExpanded = 'false'
  const caption = el('span', '', text ? '' : label)
  toggle.prepend(caption)
  if (text) container.append(el('span', '', text.length > 300 ? text.slice(0, 300).trimEnd() + '…' : text))
  container.append(toggle)
  article.prepend(container)
}
