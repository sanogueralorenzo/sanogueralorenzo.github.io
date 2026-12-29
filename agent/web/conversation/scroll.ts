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

export function revealCard(card: Element) {
  card.scrollIntoView({ block: 'start' })
  updateScroll()
}

export function followLatest(reply?: HTMLElement | null) {
  bottom()
  if (!reply) return
  const start = reply.querySelector(':scope > .prior-reply + *') ?? reply.closest('.bubble')
  if (!start) return
  const offset = start.getBoundingClientRect().top - main.getBoundingClientRect().top
  if (offset < 0) {
    main.scrollTop += offset
    updateScroll()
  }
}

const resize = new ResizeObserver(() => {
  if (!jump.hidden || conversation.hidden || conversation.querySelector('details[open]')) return updateScroll()
  const card = conversation.querySelector('#timeline > .current')
  if (card && card.getBoundingClientRect().top >= main.getBoundingClientRect().top) revealCard(card)
  else bottom()
})
resize.observe(main)
resize.observe(conversation)
icon(jump, 'Latest messages', ArrowDown)
jump.onclick = bottom
main.onscroll = updateScroll
