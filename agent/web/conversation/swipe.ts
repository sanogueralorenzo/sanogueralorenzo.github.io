import { Archive, Mic } from 'lucide'
import type { Card } from '../chats/types'
import { $, button } from '../ui'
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
  let action: HTMLButtonElement | undefined
  const distance = (touch: Touch) => touch.clientX - start.clientX
  function move(event: TouchEvent) {
    if (event.touches.length !== 1 || !getSelection()?.isCollapsed || !event.cancelable) return close()
    const dx = distance(event.touches[0])
    const dy = event.touches[0].clientY - start.clientY
    if (!action) {
      if (Math.max(Math.abs(dx), Math.abs(dy)) < 9) return
      if (Math.abs(dx) < Math.abs(dy) * 1.5) return close()
      const target = dx > 0 ? mic : box
      if (target.disabled) return close()
      action = button(dx > 0 ? 'Dictate' : 'Archive', () => {
        close()
        target.click()
      }, dx > 0 ? Mic : Archive)
      action.className = dx > 0 ? 'swipe-action left' : 'swipe-action'
      const viewport = $('main').getBoundingClientRect()
      const bounds = card.getBoundingClientRect()
      action.style.paddingTop = Math.max(0, viewport.top - bounds.top) + 'px'
      action.style.paddingBottom = Math.max(0, bounds.bottom - viewport.bottom) + 'px'
      card.append(action)
      card.classList.add('swiping')
    }
    event.preventDefault()
    if (action.classList.contains('left') !== (dx > 0)) return close()
    const travel = Math.abs(dx)
    if (travel >= threshold) {
      navigator.vibrate?.(10)
      return action.click()
    }
    action.style.width = Math.min(1, travel / fullCover) * 100 + '%'
    const easeOut = 1 - (1 - travel / threshold) ** 2
    action.style.setProperty('--swipe-progress', String(easeOut))
  }
  signal.onabort = () => {
    if (!action) return
    action.remove()
    card.classList.remove('swiping')
  }
  function finish(event: TouchEvent) {
    card.removeEventListener('touchmove', move)
    const dx = distance(event.changedTouches[0])
    if (!action || Math.abs(dx) < 24) return close()
    action.style.removeProperty('width')
    action.style.removeProperty('--swipe-progress')
    document.addEventListener('pointerdown', e => {
      if (!action?.contains(e.target as Node)) close()
    }, { capture: true, signal })
    document.addEventListener('keydown', close, { signal })
    $('main').addEventListener('scroll', close, { signal })
  }
  card.addEventListener('touchmove', move, { passive: false, signal })
  card.addEventListener('touchcancel', close, { signal })
  card.addEventListener('touchend', finish, { signal, once: true })
}
