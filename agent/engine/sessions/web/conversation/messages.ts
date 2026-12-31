import { Play } from 'lucide'
import { button, el } from '../ui'
import { deliver } from '../delivery'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { appendPrompt } from './prompt'
import { appendProgress, workingReply } from './progress'
import { markdown } from './format'
import { appendImages } from './media'
import { appendApproval } from './approval'

type Options = {
  parent?: Row
  previous?: Row
  article?: HTMLElement
  readOnly?: boolean
}

function isWorking(row: Row) {
  return row.state === 'working' && !row.approval
}

function sameAnswer(row: Row, other: Row) {
  return row.state === other.state && isWorking(row) === isWorking(other) &&
    row.answer === other.answer && row.progress === other.progress &&
    row.uploadExtension === other.uploadExtension && row.images.length === other.images.length &&
    row.images.every((kind, i) => kind === other.images[i])
}

export function message(row: Row, { parent, previous, article: existing, readOnly }: Options) {
  const { id, answer, approval } = row
  const article = el('article')
  if (readOnly) article.className = 'bubble'
  article.id = (readOnly ? 'h-' : 'm-') + id
  if (readOnly) appendPrompt(article, row, previous?.id === row.parent ? previous : parent, existing)
  const working = isWorking(row)
  if (readOnly) appendProgress(article, row, existing)
  if (working || answer || row.images.includes('generated')) {
    const cached = existing && previous && sameAnswer(row, previous) && existing.querySelector<HTMLElement>(':scope > .answer')
    const body = cached || (working ? workingReply(row.progress) : markdown(answer, id))
    appendImages(body, row, 'generated')
    article.append(body)
  }
  if (row.error) article.append(el('p', 'error', row.error))
  if (approval) appendApproval(article, row, readOnly)
  else if (!working && row.state !== 'ready') {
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
      button('Dismiss', () => api('dismissSteer', { ...data, turn: row.turn })),
    )
    article.append(panel)
  }
  if (!existing) return article
  const activity = existing.querySelector(':scope > #activity')
  if (activity) article.append(activity)
  existing.replaceChildren(...article.childNodes)
  return existing
}
