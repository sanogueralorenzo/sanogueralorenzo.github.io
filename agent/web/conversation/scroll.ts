import { ArrowDown } from 'lucide'
import { $, dialog, icon } from '../ui'

const main = $('main')
const conversation = $('#conversation')
const jump = $('#jump')
let top = 0

export function nearBottom() {
  return main.scrollHeight - main.scrollTop - main.clientHeight <= 2
}

export function updateScroll() {
  top = main.scrollTop
  const hide = nearBottom()
  if (jump.hidden !== hide) jump.hidden = hide
}

export function bottom() {
  main.scrollTop = main.scrollHeight
  updateScroll()
}

export function followLatest(reply?: HTMLElement | null) {
  bottom()
  if (!reply) return
  const start = reply.closest('.bubble') || reply.firstElementChild
  if (!start) return
  const offset = start.getBoundingClientRect().top - main.getBoundingClientRect().top
  if (offset < 0) {
    main.scrollTop += offset
    updateScroll()
  }
}

const resize = new ResizeObserver(() => {
  const expanded = conversation.querySelector('details[open]:not(.earlier-turns:not([open]) *)')
  if (jump.hidden && !conversation.hidden && !expanded) bottom()
  else updateScroll()
})
resize.observe(main)
resize.observe(conversation)
icon(jump, 'Latest messages', ArrowDown)
jump.onclick = bottom

export function onReachTop(loadEarlier: () => void) {
  main.onscroll = () => {
    if (main.scrollTop === top) return
    if (main.scrollTop < top && main.scrollTop < 140) loadEarlier()
    updateScroll()
  }
  main.addEventListener('wheel', event => {
    if (event.deltaY < 0 && main.scrollTop <= 0 && !event.ctrlKey) loadEarlier()
  }, { passive: true })
  let touchY = 0
  main.addEventListener('touchstart', event => {
    touchY = event.touches[0].clientY
  }, { passive: true })
  main.addEventListener('touchmove', event => {
    if (event.touches.length === 1 && main.scrollTop <= 0 && event.touches[0].clientY > touchY + 16) {
      touchY = Infinity
      loadEarlier()
    }
  }, { passive: true })
  document.addEventListener('keydown', event => {
    if (dialog.open || main.scrollTop > 0 || event.defaultPrevented) return
    if (event.target !== document.body && event.target !== main) return
    if (['ArrowUp', 'PageUp', 'Home'].includes(event.key)) loadEarlier()
  })
}
