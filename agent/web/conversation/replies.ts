import { ChevronDown, createElement } from 'lucide'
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

function compact(answer: HTMLElement, media = false) {
  const text = Array.from(answer.childNodes, block => preview(block).trim()).filter(Boolean).join('\n')
  if (!text && !media) return
  const details = el('details', 'earlier-reply')
  const summary = el('summary')
  const toggle = el('span', 'reply-toggle')
  toggle.append(el('span', '', media ? 'Show media' : 'Show more'), el('span', '', 'Show less'), createElement(ChevronDown))
  summary.append(el('span', 'reply-preview', text.length > 300 ? text.slice(0, 300).trimEnd() + '…' : text), toggle)
  answer.replaceWith(details)
  details.append(summary, answer)
}

const sizes = new ResizeObserver(entries => {
  for (const { target, contentRect } of entries) {
    if (!(target instanceof HTMLElement) || !contentRect.height) continue
    if (contentRect.height <= 2 * parseFloat(getComputedStyle(target).lineHeight)) continue
    sizes.unobserve(target)
    compact(target)
  }
})

export function compactReplies(container: HTMLElement) {
  sizes.disconnect()
  const replies = container.querySelectorAll<HTMLElement>('article > .answer:not(.working), article > .earlier-reply')
  replies.forEach((reply, index) => {
    const media = !!reply.querySelector('.inline-media')
    if (media && reply.parentElement?.matches('.bubble > .previous-turn')) {
      if (reply.classList.contains('answer')) compact(reply, true)
    } else if (!media && index < replies.length - 1) {
      if (reply.classList.contains('answer')) sizes.observe(reply)
    } else if (reply instanceof HTMLDetailsElement) {
      reply.replaceWith(reply.lastElementChild!)
    }
  })
}
