import { ArrowDown } from 'lucide'
import { $, icon } from '../ui'

const main = $('main')
const conversation = $('#conversation')
const jump = $('#jump')

export function nearBottom() {
  return main.scrollHeight - main.scrollTop - main.clientHeight <= 2
}

export function updateScroll() {
  const hide = nearBottom()
  if (jump.hidden !== hide) jump.hidden = hide
}

export function bottom() {
  main.scrollTop = main.scrollHeight
  updateScroll()
}

export function revealCard(card: Element, previousTop?: number) {
  const view = main.getBoundingClientRect()
  if (previousTop === undefined || previousTop < view.top || previousTop >= view.bottom) {
    card.scrollIntoView({ block: 'start' })
  } else {
    const bounds = card.getBoundingClientRect()
    const visibleHeight = Math.min(bounds.height, view.height / 2)
    const top = Math.min(previousTop, view.bottom - visibleHeight)
    main.scrollTop += bounds.top - top
  }
  updateScroll()
}

const resize = new ResizeObserver(() => {
  if (!jump.hidden || conversation.hidden || conversation.querySelector('.expanded details[open]')) return updateScroll()
  bottom()
})
resize.observe(main)
resize.observe(conversation)
icon(jump, 'Latest messages', ArrowDown)
jump.onclick = bottom
main.onscroll = updateScroll

const indicators = new Set<Element>()
const visibility = new IntersectionObserver(changes => {
  for (const change of changes) change.target.classList.toggle('offscreen', !change.isIntersecting)
}, { root: main })

conversation.addEventListener('animationstart', event => {
  const node = event.target
  if (!(node instanceof Element) || !node.matches('.busy, .work-text')) return
  indicators.add(node)
  visibility.observe(node)
})

new MutationObserver(() => {
  for (const node of indicators) {
    if (node.isConnected) continue
    visibility.unobserve(node)
    indicators.delete(node)
  }
}).observe(conversation, { childList: true, subtree: true })
