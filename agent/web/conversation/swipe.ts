import { Archive, Mic, createElement } from 'lucide'
import type { Card } from '../chats/types'
import { $, button, el } from '../ui'
import { dictateTo } from '../voice/card'
import { archive } from './archive'

const deadZone = 9
const threshold = 120
const fullCover = threshold * 0.9
const motion = matchMedia('(prefers-reduced-motion: no-preference)')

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

function feedback(card: HTMLElement, mic: HTMLButtonElement, box: HTMLButtonElement) {
  document.querySelector('.swipe-feedback')?.remove()
  const viewport = $('main').getBoundingClientRect()
  const bounds = card.getBoundingClientRect()
  const top = Math.max(viewport.top, bounds.top)
  const layer = el('div', 'swipe-feedback')
  layer.setAttribute('aria-hidden', 'true')
  layer.style.top = top + 'px'
  layer.style.left = bounds.left + 'px'
  layer.style.width = bounds.width + 'px'
  layer.style.height = Math.min(viewport.bottom, bounds.bottom) - top + 'px'
  const overlay = el('div', 'swipe-action')
  layer.append(overlay)
  document.body.append(layer)

  function draw(travel: number) {
    overlay.classList.toggle('ready', travel >= threshold)
    overlay.style.width = Math.min(1, travel / fullCover) * 100 + '%'
    overlay.style.setProperty('--swipe-progress', String(Math.min(1, travel / threshold)))
  }

  let action: HTMLButtonElement | undefined
  function show(dx: number) {
    const target = dx > 0 ? mic : box
    overlay.hidden = Math.abs(dx) < deadZone || target.disabled
    card.classList.toggle('swiping', !overlay.hidden)
    if (overlay.hidden) return
    if (action !== target) {
      action = target
      overlay.classList.toggle('left', target === mic)
      overlay.replaceChildren(createElement(target === mic ? Mic : Archive))
    }
    draw(Math.abs(dx))
  }

  function finish(dx?: number) {
    card.classList.remove('swiping')
    if (dx === undefined || !action || overlay.hidden) return layer.remove()
    const commit = (action === mic ? dx : -dx) >= threshold
    if (motion.matches) {
      if (commit) draw(threshold)
      const exit = { duration: 150, easing: 'ease-out', fill: 'forwards' } as const
      const animation = commit
        ? layer.animate({ opacity: 0 }, { ...exit, delay: 90 })
        : overlay.animate({ translate: action === mic ? '-100%' : '100%' }, exit)
      animation.onfinish = () => layer.remove()
    } else layer.remove()
    if (commit) action.click()
  }
  return { show, finish }
}

function swipe(card: HTMLElement, start: Touch, mic: HTMLButtonElement, box: HTMLButtonElement) {
  const controller = new AbortController()
  const { signal } = controller
  let gesture: ReturnType<typeof feedback> | undefined
  const distance = (touch: Touch) => touch.clientX - start.clientX
  function close() {
    controller.abort()
    gesture?.finish()
  }
  function move(event: TouchEvent) {
    if (event.touches.length !== 1 || !getSelection()?.isCollapsed || !event.cancelable || !card.isConnected) return close()
    const dx = distance(event.touches[0])
    if (!gesture) {
      const travel = Math.abs(dx)
      const vertical = Math.abs(event.touches[0].clientY - start.clientY)
      if (Math.max(travel, vertical) < deadZone) return
      if (travel < vertical * 1.5) return close()
      gesture = feedback(card, mic, box)
    }
    event.preventDefault()
    gesture.show(dx)
  }
  function finish(event: TouchEvent) {
    if (event.touches.length || !card.isConnected || $('#compose').hidden) return close()
    controller.abort()
    gesture?.finish(distance(event.changedTouches[0]))
  }
  card.addEventListener('touchmove', move, { passive: false, signal })
  card.addEventListener('touchcancel', close, { signal })
  card.addEventListener('touchend', finish, { signal, once: true })
}
