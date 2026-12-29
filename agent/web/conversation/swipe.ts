import { Archive, Mic, createElement } from 'lucide'
import type { Card } from '../chats/types'
import { currentDraft } from '../composer/drafts'
import { $, button, el } from '../ui'
import { dictateTo } from '../voice/card'
import { archive } from './archive'

const duration = 300
const deadZone = 9
const threshold = 120
const fullCover = threshold * 0.9
const ease = 'cubic-bezier(0.22, 0.7, 0.32, 1)'
const motion = matchMedia('(prefers-reduced-motion: no-preference)')

export function cardActions(card: HTMLElement, header: HTMLElement, row: Card) {
  const name = row.title || row.project
  function activate(origin: HTMLButtonElement) {
    if (!motion.matches) return 0
    if (!card.querySelector(':scope > .swipe-feedback')) feedback(card, mic, box).commit(origin)
    return duration
  }
  const mic = button('Dictate to ' + name, () => {
    if (currentDraft().sending) return
    activate(mic)
    return dictateTo(row)
  }, Mic)
  const box = button('Archive ' + name, () => archive(row, card, () => activate(box)), Archive)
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
  const layer = el('div', 'swipe-feedback')
  layer.setAttribute('aria-hidden', 'true')
  const overlay = el('div', 'swipe-action')
  const badge = el('div', 'swipe-badge')
  overlay.append(badge)
  layer.append(overlay)
  card.append(layer)

  const main = $('main')
  function fit() {
    const viewport = main.getBoundingClientRect()
    const bounds = layer.getBoundingClientRect()
    overlay.style.top = Math.max(0, viewport.top - bounds.top) + 'px'
    overlay.style.bottom = Math.max(0, bounds.bottom - viewport.bottom) + 'px'
    return { left: bounds.left, top: Math.max(viewport.top, bounds.top) }
  }
  const observer = new ResizeObserver(fit)
  observer.observe(layer)
  observer.observe(main)
  main.addEventListener('scroll', fit)

  function remove() {
    observer.disconnect()
    main.removeEventListener('scroll', fit)
    layer.remove()
  }

  let action: HTMLButtonElement | undefined
  function draw(target: HTMLButtonElement, travel: number) {
    if (action !== target) {
      action = target
      overlay.classList.toggle('left', target === mic)
      badge.replaceChildren(createElement(target === mic ? Mic : Archive))
    }
    const ready = travel >= threshold
    if (overlay.classList.contains('ready') !== ready) {
      overlay.classList.toggle('ready', ready)
      for (const animation of badge.getAnimations()) animation.cancel()
      if (ready && motion.matches)
        badge.animate({ scale: [0.9, 1.1, 1] }, { duration: 260, easing: ease })
    }
    overlay.style.width = Math.min(1, travel / fullCover) * 100 + '%'
    overlay.style.setProperty('--swipe-progress', String(Math.min(1, travel / threshold)))
  }

  function show(dx: number) {
    const target = dx > 0 ? mic : box
    layer.hidden = Math.abs(dx) < deadZone || target.disabled
    card.classList.toggle('swiping', !layer.hidden)
    if (layer.hidden) return
    if (!action && motion.matches) overlay.animate({ opacity: [0, 1] }, { duration: 100, easing: ease })
    draw(target, Math.abs(dx))
  }

  function commit(origin?: HTMLButtonElement) {
    if (!motion.matches) return remove()
    if (origin) {
      draw(origin, threshold)
      const icon = origin.getBoundingClientRect()
      const bounds = fit()
      const x = icon.left + icon.width / 2 - bounds.left
      const y = icon.top + icon.height / 2 - bounds.top
      overlay.animate([
        {
          translate: `calc(${x}px - 50%) calc(${y}px - 50%)`,
          clipPath: 'inset(calc(50% - var(--icon-face) / 2) round var(--icon-face))',
        },
        { translate: '0 0', clipPath: 'inset(0 round 20px)' },
      ], { duration: 150, easing: ease })
    }
    layer.animate([
      { opacity: 1, offset: 0.4, easing: 'cubic-bezier(0.4, 0, 0.4, 1)' },
      { opacity: 0 },
    ], { duration, fill: 'forwards' }).onfinish = remove
  }

  function finish(dx?: number) {
    card.classList.remove('swiping')
    if (dx === undefined || !action || layer.hidden) return remove()
    if ((action === mic ? dx : -dx) >= threshold) {
      draw(action, threshold)
      commit()
      action.click()
    } else if (motion.matches) {
      overlay.animate({ translate: action === mic ? '-100%' : '100%' },
        { duration: 150, easing: ease, fill: 'forwards' }).onfinish = remove
    } else remove()
  }
  return { show, finish, commit }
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
