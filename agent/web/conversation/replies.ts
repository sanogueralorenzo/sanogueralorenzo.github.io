import { ChevronDown, createElement } from 'lucide'
import { el } from '../ui'

function compact(answer: HTMLElement) {
  const text = Array.from(answer.children, block => {
    const source = block.tagName === 'PRE' ? block.querySelector('code') : block
    return source?.textContent.trim()
  }).filter(Boolean).join('\n') || answer.textContent.trim()
  if (text.length <= 300 && text.split('\n', 6).length < 6) return
  const details = el('details', 'earlier-reply')
  const summary = el('summary')
  const toggle = el('span', 'reply-toggle')
  toggle.append(el('span', '', 'Show more'), el('span', '', 'Show less'), createElement(ChevronDown))
  summary.append(el('span', 'reply-preview', text.length > 300 ? text.slice(0, 300).trimEnd() + '…' : text), toggle)
  answer.replaceWith(details)
  details.append(summary, answer)
}

export function compactReplies(container: HTMLElement) {
  const replies = container.querySelectorAll<HTMLElement>('article > .answer:not(.working), article > .earlier-reply')
  replies.forEach((reply, index) => {
    if (index < replies.length - 1) {
      if (reply.classList.contains('answer')) compact(reply)
    } else if (reply instanceof HTMLDetailsElement) {
      reply.replaceWith(reply.lastElementChild!)
    }
  })
}
