import { ArrowDown, ArrowUp, createElement } from 'lucide'
import { isActive } from '../chats/types'
import { $ } from '../ui'
import type { Entry } from './bubbles'

function arrange(container: HTMLElement, cards: readonly Entry[]) {
  for (const [index, { node }] of cards.entries()) {
    const slot = container.children[index]
    if (slot !== node) container.insertBefore(node, slot ?? null)
  }
}

function neighbor(key: 'ArrowUp' | 'ArrowDown') {
  const arrow = createElement(key === 'ArrowUp' ? ArrowUp : ArrowDown)
  arrow.classList.add('neighbor')
  arrow.setAttribute('aria-hidden', 'true')
  return (entry?: Entry) => {
    const title = entry?.node.querySelector('.card-title')
    if (title === arrow.parentElement) return
    if (arrow.parentElement?.ariaKeyShortcuts === key) arrow.parentElement.removeAttribute('aria-keyshortcuts')
    if (!title) return arrow.remove()
    title.ariaKeyShortcuts = key
    title.append(arrow)
  }
}

export function focusLayout() {
  const live = $('#live')
  const earlier = $('#earlier-chats')
  const focus = $('#timeline')
  const later = $('#later-chats')
  const above = neighbor('ArrowUp')
  const below = neighbor('ArrowDown')

  return (cards: readonly Entry[]) => {
    const running = cards.filter(({ row }) => isActive(row))
    const finished = cards.filter(({ row }) => !isActive(row))
    const order = [...running, ...finished]
    const index = order.findIndex(({ node }) => node.classList.contains('current'))
    const selected = order[index]
    above(order[index - 1])
    below(selected && order[index + 1])
    const background: Entry[] = []
    const before: Entry[] = []
    const center: Entry[] = []
    const after: Entry[] = []
    for (const [i, entry] of order.entries()) {
      if (i < running.length && entry !== selected) background.push(entry)
      else if (!selected || Math.abs(index - i) <= 1) center.push(entry)
      else if (i < index) before.push(entry)
      else after.push(entry)
    }
    arrange(live, background)
    arrange(earlier, before)
    arrange(focus, center)
    arrange(later, after)
    return selected
  }
}
