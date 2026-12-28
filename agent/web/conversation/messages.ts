import { Play, Square } from 'lucide'
import { button, el, sheet } from '../ui'
import { deliver } from '../delivery'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { fileLink } from './files'
import { appendProgress } from './progress'
import { markdown } from './format'
import { mediaLink, nativeImage } from './media'

function previewText(text: string) {
  const plain = text
    .replace(/^#+\s+/gm, '')
    .replace(/[*_`]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
  return plain.length > 100 ? plain.slice(0, 100).trimEnd() + '…' : plain
}

export async function showReference(id: string, quote = '') {
  const original = document.getElementById('m-' + id)
  if (original) return original.scrollIntoView({ block: 'center' })
  const source = id ? await api('message', { key: id }) : { text: quote, answer: '' }
  sheet('Earlier message', el('p', '', source.text), markdown(source.answer, id))
}

const prompts = new ResizeObserver((entries) => {
  for (const { target } of entries) {
    const node = target as HTMLElement
    const long = node.scrollHeight > 3 * parseFloat(getComputedStyle(node).lineHeight) + 1
    if (long) {
      node.setAttribute('role', 'button')
      node.tabIndex = 0
      node.ariaExpanded ??= 'false'
    } else {
      node.removeAttribute('role')
      node.removeAttribute('tabindex')
      node.removeAttribute('aria-expanded')
    }
  }
})

function promptText(text: string) {
  const media = mediaLink(text.trim())
  if (media) {
    const node = el('div', 'prompt-media')
    node.dataset.url = text
    node.append(media)
    return node
  }
  const node = el('div', 'prompt', text)
  node.onclick = () => {
    if (!node.ariaExpanded || !getSelection()?.isCollapsed) return
    node.ariaExpanded = String(node.ariaExpanded !== 'true')
    node.scrollIntoView({ block: 'nearest' })
  }
  node.onkeydown = (event) => {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault()
      node.click()
    }
  }
  prompts.observe(node)
  return node
}

export function message(row: Row, parent?: Row, previous?: HTMLElement, sameAnswer = false, prompts = previous) {
  const { id, text, answer, approval } = row
  const article = el('article')
  article.id = 'm-' + id
  const call = (action: 'stop' | 'approve' | 'dismissSteer', fields: object = {}) =>
    api(action, { key: id, turn: row.turn, ...fields })
  const bubble = el('div', 'bubble')
  if (row.quote || row.parent) {
    const reference = button(
      previewText(row.quote || parent?.answer || parent?.text || 'Earlier message'),
      () => showReference(row.parent, row.quote),
    )
    reference.className = 'reference'
    reference.prepend(el('strong', '', row.quote === parent?.text ? 'You · ' : 'Agent · '))
    bubble.append(reference)
  }
  if (row.uploaded)
    bubble.append(prompts?.querySelector('.bubble .attachment') || fileLink(id, '', row.file))
  else if (row.file) bubble.append(el('small', '', row.file))
  for (const [index, kind] of row.images.entries()) {
    if (kind === 'upload') bubble.append(nativeImage(id, index, prompts))
  }
  if (text) {
    const prompt = prompts?.querySelector<HTMLElement>('.prompt, .prompt-media')
    bubble.append(prompt && (prompt.dataset.url ?? prompt.textContent) === text ? prompt : promptText(text))
  }
  if (bubble.childElementCount) article.append(bubble)
  for (const steer of row.steers) article.append(el('div', 'bubble steer', steer))
  const working = row.state === 'working' && (!approval || !!row.progress)
  appendProgress(article, row, previous)
  if (working || answer || row.images.includes('generated')) {
    const cached = sameAnswer && previous?.querySelector<HTMLElement>(':scope > .answer, :scope > .earlier-reply')
    const body = cached || (working ? markdown(row.progress || 'Working', '') : markdown(answer, id))
    if (working && !cached) {
      body.classList.add('working')
      body.setAttribute('role', 'status')
    }
    for (const [index, kind] of row.images.entries()) {
      if (kind === 'generated' && !body.querySelector('[data-image="' + index + '"]'))
        body.append(nativeImage(id, index))
    }
    article.append(body)
  }
  const stop = row.canStop && row.state === 'working' ? button('Stop', () => call('stop'), Square) : null
  if (stop) {
    stop.className = 'stop'
    if (!approval) article.append(stop)
  }
  if (row.error) article.append(el('p', 'error', row.error))
  if (approval) {
    const panel = el('div', 'panel approval')
    const allow = button('Allow', () => call('approve', { approvalId: approval.id, allow: true }))
    allow.className = 'primary'
    const choices = el('div', 'choices')
    if (stop) choices.append(stop)
    choices.append(button('Decline', () => call('approve', { approvalId: approval.id, allow: false })), allow)
    panel.append(el('strong', '', 'Allow this action?'), el('pre', '', approval.text), choices)
    article.append(panel)
  } else if (!working && row.state !== 'ready') {
    const state = el('div', 'state')
    state.setAttribute('role', 'status')
    const label = row.state === 'stopped' ? 'Stopped' : row.state === 'reconnecting' ? 'Reconnecting' : 'Couldn’t finish'
    state.append(el('span', row.state, label))
    if (row.state === 'stopped' && row.turn)
      state.append(
        button('Continue', () => deliver({ key: id, text: 'Continue.' }), Play, true),
      )
    article.append(state)
  }
  if (row.recovery) {
    const data = { key: id, recoveryId: row.recovery.id }
    const panel = el('div', 'panel')
    panel.append(
      el('p', '', 'Check delivery before resending “' + row.recovery.text + '”'),
      button('Resend', () => deliver(data)),
      button('Dismiss', () => call('dismissSteer', data)),
    )
    article.append(panel)
  }
  return article
}
