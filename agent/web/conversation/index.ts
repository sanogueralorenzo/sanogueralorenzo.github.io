import { api } from '../connection'
import { currentDraft } from '../composer/drafts'
import type { Row } from '../chats/types'
import { compactReplies } from './replies'
import { message } from './messages'
import { updateProgress } from './progress'
import { bottom, followLatest, nearBottom, onReachTop, updateScroll } from './scroll'
import { $, el, toast } from '../ui'

const main = $('main')
const conversation = $('#conversation')
const past = $('#past')
const current = $('#current')
const jump = $('#jump')
const sending = $('#sending')
let history: { before: string; more: boolean; loading: boolean } | undefined

onReachTop(loadEarlier)

export function showConversation() {
  const { sending: request, session } = currentDraft()
  sending.hidden = !request || !!document.getElementById('m-' + request)
  conversation.hidden = sending.hidden && !current.childElementCount && !$('#timeline').childElementCount
  $('#empty').hidden = !conversation.hidden || !!session
}

export function renderSending() {
  if (sending.hidden && !currentDraft().sending) return
  const starting = sending.hidden
  showConversation()
  if (starting && !sending.hidden) bottom()
}

export function voiceReply(reply: HTMLElement | undefined, text: string) {
  const follow = nearBottom()
  if (!reply?.isConnected) {
    reply = el('p', 'answer')
    current.append(reply)
    showConversation()
  }
  reply.append(text)
  if (follow) bottom()
  else updateScroll()
  return reply
}

async function loadEarlier(limit?: number) {
  const page = history
  if (!page?.more || page.loading) return
  page.loading = true
  try {
    const { items, more } = await api('history', { before: page.before, limit })
    if (page !== history) return
    const parents = new Map(items.map(row => [row.id, row]))
    const nodes = items.map(row => message(row, parents.get(row.parent)))
    const anchor = past.firstElementChild || current
    const offset = anchor.getBoundingClientRect().top
    past.prepend(...nodes)
    compactReplies(conversation)
    main.scrollTop += anchor.getBoundingClientRect().top - offset
    page.more = more && items.length > 0
    if (items.length) page.before = items[0].id
    updateScroll()
  } catch (error) {
    if (page === history) toast(error)
  } finally {
    page.loading = false
  }
}

export function renderProgress(row: Row, previous: Row) {
  const article = current.querySelector('article')
  if (!article || !updateProgress(article, row)) renderConversation(row, previous, false)
}

export function renderConversation(row: Row | undefined, previous: Row | undefined, force: boolean) {
  if (!row) {
    history = undefined
    past.replaceChildren()
    current.replaceChildren()
    compactReplies(conversation)
    showConversation()
    jump.hidden = true
    return
  }
  const switched = row.session !== previous?.session
  const changed = switched || row.id !== previous?.id
  const updated = changed || previous?.answer !== row.answer ||
    previous?.progress !== row.progress || previous?.state !== row.state
  const follow = switched || force || jump.hidden
  if (changed) {
    if (!switched && previous?.state === 'ready' && row.previous === previous.id && current.firstElementChild) {
      past.append(...current.children)
    } else {
      past.replaceChildren()
      history = { before: row.id, more: row.earlier, loading: false }
      void loadEarlier(2)
    }
  }
  if (previous !== row) {
    const old = changed ? undefined : current.querySelector('article') || undefined
    const parent = previous?.id === row.parent ? previous : undefined
    const article = message(row, parent, old, !updated)
    if (!old) current.replaceChildren(article)
    showConversation()
    if (updated && row.state === 'ready') compactReplies(conversation)
  }
  if (!force && !changed && row.state === 'working') return
  if (follow) followLatest(updated && row.state !== 'working' ? current.querySelector('article') : null)
  else updateScroll()
}
