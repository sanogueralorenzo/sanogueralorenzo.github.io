import { ChevronDown, createElement } from 'lucide'
import { el } from '../ui'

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
