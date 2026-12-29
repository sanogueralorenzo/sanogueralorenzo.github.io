import { Archive, Mic, createElement } from 'lucide'
import type { Card } from '../chats/types'
import { $, button, el } from '../ui'
import { dictateTo } from '../voice/card'
import { archive } from './archive'

const threshold = 120
const fullCover = threshold * 0.9

export function cardActions(card: HTMLElement, header: HTMLElement, row: Card) {
  const name = row.title || row.project
  const mic = button('Dictate to ' + name, () => dictateTo(row), Mic)
  const box = button('Archive ' + name, () => archive(row), Archive)
  box.disabled = row.state === 'working' || row.state === 'reconnecting'
  mic.className = 'card-mic'
  box.className = 'card-archive'
  if (card.classList.contains('compact')) header.append(mic)
  header.append(box)
  card.addEventListener('touchstart', event => {
    if (event.touches.length !== 1 || $('#compose').hidden || !getSelection()?.isCollapsed) return
    if (event.target instanceof Element && event.target.closest('button:not(.card-title), a, input, textarea, pre, video, audio, table')) return
    swipe(card, event.touches[0], mic, box)
  }, { passive: true })
}

function swipe(card: HTMLElement, start: Touch, mic: HTMLButtonElement, box: HTMLButtonElement) {
  const controller = new AbortController()
  const { signal } = controller
  const close = () => controller.abort()
  let gesture: { target: HTMLButtonElement; overlay: HTMLDivElement } | undefined
  const distance = (touch: Touch) => touch.clientX - start.clientX
  function move(event: TouchEvent) {
    if (event.touches.length !== 1 || !getSelection()?.isCollapsed || !event.cancelable) return close()
    const dx = distance(event.touches[0])
    const dy = event.touches[0].clientY - start.clientY
    if (!gesture) {
      if (Math.max(Math.abs(dx), Math.abs(dy)) < 9) return
      if (Math.abs(dx) < Math.abs(dy) * 1.5) return close()
      const target = dx > 0 ? mic : box
      if (target.disabled) return close()
      const overlay = el('div', dx > 0 ? 'swipe-action left' : 'swipe-action')
      overlay.setAttribute('aria-hidden', 'true')
      overlay.append(createElement(dx > 0 ? Mic : Archive))
      gesture = { target, overlay }
      const viewport = $('main').getBoundingClientRect()
      const bounds = card.getBoundingClientRect()
      overlay.style.paddingTop = Math.max(0, viewport.top - bounds.top) + 'px'
      overlay.style.paddingBottom = Math.max(0, bounds.bottom - viewport.bottom) + 'px'
      card.append(overlay)
      card.classList.add('swiping')
    }
    event.preventDefault()
    const { target, overlay } = gesture
    const travel = Math.min(threshold, target === mic ? dx : -dx)
    if (travel <= 0) return close()
    overlay.style.width = Math.min(1, travel / fullCover) * 100 + '%'
    const easeOut = 1 - (1 - travel / threshold) ** 2
    overlay.style.setProperty('--swipe-progress', String(easeOut))
  }
  signal.onabort = () => {
    if (!gesture) return
    gesture.overlay.remove()
    card.classList.remove('swiping')
  }
  function finish(event: TouchEvent) {
    close()
    if (!gesture || event.touches.length || !card.isConnected || $('#compose').hidden) return
    const dx = distance(event.changedTouches[0])
    const travel = gesture.target === mic ? dx : -dx
    if (travel >= threshold) gesture.target.click()
  }
  card.addEventListener('touchmove', move, { passive: false, signal })
  card.addEventListener('touchcancel', close, { signal })
  card.addEventListener('touchend', finish, { signal, once: true })
}
