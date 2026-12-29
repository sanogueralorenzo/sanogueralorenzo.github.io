import { Play, Square } from 'lucide'
import { button, el } from '../ui'
import { deliver } from '../delivery'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { appendPrompt } from './prompt'
import { appendProgress, workingReply } from './progress'
import { markdown } from './format'
import { appendImages } from './media'
import { previousReply } from './replies'

type Options = {
  parent?: Row
  prior?: Row
  previous?: HTMLElement
  sameAnswer?: boolean
  readOnly?: boolean
}

export function sameAnswer(row: Row, other: Row) {
  return row.state === other.state && row.answer === other.answer && row.progress === other.progress &&
    row.uploadExtension === other.uploadExtension && row.images.length === other.images.length &&
    row.images.every((kind, i) => kind === other.images[i])
}

export function message(row: Row, { parent, prior, previous, sameAnswer, readOnly }: Options) {
  const { id, answer, approval } = row
  const article = el('article')
  article.id = (readOnly ? 'h-' : 'm-') + id
  const call = (action: 'stop' | 'approve' | 'dismissSteer', fields: object = {}) =>
    api(action, { key: id, turn: row.turn, ...fields })
  if (!readOnly && row.earlier && (row.state === 'working' || row.state === 'reconnecting')) {
    article.append(previous?.querySelector(':scope > .prior-reply') || previousReply(row, prior))
  }
  appendPrompt(article, row, parent, previous)
  const activity = previous?.querySelector(':scope > #activity')
  if (activity) article.append(activity)
  const working = row.state === 'working' && (!approval || !!row.progress)
  appendProgress(article, row, previous)
  if (working || answer || row.images.includes('generated')) {
    const cached = sameAnswer && previous?.querySelector<HTMLElement>(':scope > .answer')
    const body = cached || (working ? workingReply(row.progress) : markdown(answer, id))
    appendImages(body, row, 'generated')
    article.append(body)
  }
  const stop = !readOnly && row.canStop && row.state === 'working' ? button('Stop', () => call('stop'), Square) : null
  if (stop) {
    stop.className = 'stop'
    if (!approval) article.append(stop)
  }
  if (row.error) article.append(el('p', 'error', row.error))
  if (approval) {
    const panel = el('div', 'panel approval')
    panel.append(el('strong', '', readOnly ? 'Waiting for approval' : 'Allow this action?'), el('pre', '', approval.text))
    if (!readOnly) {
      const allow = button('Allow', () => call('approve', { approvalId: approval.id, allow: true }))
      allow.className = 'primary'
      const choices = el('div', 'choices')
      if (stop) choices.append(stop)
      choices.append(button('Decline', () => call('approve', { approvalId: approval.id, allow: false })), allow)
      panel.append(choices)
    }
    article.append(panel)
  } else if (!working && row.state !== 'ready') {
    const state = el('div', 'state')
    state.setAttribute('role', 'status')
    const label = row.state === 'stopped' ? 'Stopped' : row.state === 'reconnecting' ? 'Reconnecting' : 'Couldn’t finish'
    state.append(el('span', row.state, label))
    if (!readOnly && row.state === 'stopped' && row.turn)
      state.append(
        button('Continue', () => deliver({ key: id, text: 'Continue.' }), Play, true),
      )
    article.append(state)
  }
  if (!readOnly && row.recovery) {
    const data = { key: id, recoveryId: row.recovery.id }
    const panel = el('div', 'panel')
    panel.append(
      el('p', '', 'Check delivery before resending “' + row.recovery.text + '”'),
      button('Resend', () => deliver(data)),
      button('Dismiss', () => call('dismissSteer', data)),
    )
    article.append(panel)
  }
  if (!previous) return article
  const preview = sameAnswer && previous.querySelector(':scope > .reply-preview')
  if (preview) article.prepend(preview)
  previous.replaceChildren(...article.childNodes)
  return previous
}
