import { ChevronDown, createElement } from 'lucide'
import { el } from '../ui'

function compact(answer: HTMLElement) {
  const text = Array.from(answer.children, block => {
    const source = block.tagName === 'PRE' ? block.querySelector('code') : block
    return source?.textContent.trim()
  }).filter(Boolean).join('\n') || answer.textContent.trim()
  if (!text || answer.querySelector('.inline-media')) return
  const details = el('details', 'earlier-reply')
  const summary = el('summary')
  const toggle = el('span', 'reply-toggle')
  toggle.append(el('span', '', 'Show more'), el('span', '', 'Show less'), createElement(ChevronDown))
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
    if (index < replies.length - 1) {
      if (reply.classList.contains('answer')) sizes.observe(reply)
    } else if (reply instanceof HTMLDetailsElement) {
      reply.replaceWith(reply.lastElementChild!)
    }
  })
}
