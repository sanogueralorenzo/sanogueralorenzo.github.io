import { Play } from 'lucide'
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
  previous?: Row
  article?: HTMLElement
  readOnly?: boolean
  focused?: boolean
}

function isWorking(row: Row) {
  return row.state === 'working' && (!row.approval || !!row.progress)
}

function sameAnswer(row: Row, other: Row) {
  return row.state === other.state && isWorking(row) === isWorking(other) &&
    row.answer === other.answer && row.progress === other.progress &&
    row.uploadExtension === other.uploadExtension && row.images.length === other.images.length &&
    row.images.every((kind, i) => kind === other.images[i])
}

export function message(row: Row, { parent, previous, article: existing, readOnly, focused }: Options) {
  const { id, answer, approval } = row
  const article = el('article')
  article.id = 'm-' + id
  const call = (action: 'approve' | 'dismissSteer', fields: object = {}) =>
    api(action, { key: id, turn: row.turn, ...fields })
  if (!readOnly && row.earlier && (row.state === 'working' || row.state === 'reconnecting')) {
    const context = existing?.querySelector(':scope > .prior-reply')
    if (context) article.append(context)
    else if (!focused) article.append(previousReply(row, previous?.id === row.previous ? previous : undefined))
  }
  appendPrompt(article, row, previous?.id === row.parent ? previous : parent, existing)
  const working = isWorking(row)
  appendProgress(article, row, existing)
  if (working || answer || row.images.includes('generated')) {
    const cached = existing && previous && sameAnswer(row, previous) && existing.querySelector<HTMLElement>(':scope > .answer')
    const body = cached || (working ? workingReply(row.progress) : markdown(answer, id))
    appendImages(body, row, 'generated')
    article.append(body)
  }
  if (row.error) article.append(el('p', 'error', row.error))
  if (approval) {
    const panel = el('div', 'panel approval')
    panel.append(el('strong', '', readOnly ? 'Waiting for approval' : 'Allow this action?'), el('pre', '', approval.text))
    if (!readOnly) {
      const allow = button('Allow', () => call('approve', { approvalId: approval.id, allow: true }))
      allow.className = 'primary'
      const choices = el('div', 'choices')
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
  if (!existing) return article
  const activity = existing.querySelector(':scope > #activity')
  if (activity && !readOnly) article.append(activity)
  existing.replaceChildren(...article.childNodes)
  return existing
}
