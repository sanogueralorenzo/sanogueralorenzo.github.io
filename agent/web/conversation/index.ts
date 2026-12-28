import { ArrowDown } from 'lucide'
import { api } from '../connection'
import { currentDraft } from '../composer/drafts'
import type { Row } from '../chats/types'
import { compactReplies } from './replies'
import { message } from './messages'
import { appendProgress } from './progress'
import { markdown } from './format'
import { $, dialog, el, icon, toast } from '../ui'

const main = $('main')
const conversation = $('#conversation')
const past = $('#past')
const current = $('#current')
const jump = $('#jump')
const sending = $('#sending')
let history: { before: string; more: boolean; loading: boolean } | undefined
let top = 0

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

function nearBottom() {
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

export function updateProgress(article: HTMLElement, row: Row) {
  const working = article.querySelector(':scope > .working')
  if (!working) return false
  appendProgress(article, row, article)
  working.classList.toggle('waiting', !row.progress)
  working.replaceChildren(...markdown(row.progress || 'Working…', '').childNodes)
  return true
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

export function followLatest(reply?: HTMLElement | null) {
  bottom()
  if (!reply) return
  const start = reply.querySelector(':scope > .source, :scope > .prompt, :scope > .progress, :scope > .answer')
  if (!start) return
  const offset = start.getBoundingClientRect().top - main.getBoundingClientRect().top
  if (offset < 0) {
    main.scrollTop += offset
    updateScroll()
  }
}

main.onscroll = () => {
  if (main.scrollTop === top) return
  if (main.scrollTop < top && main.scrollTop < 140) void loadEarlier()
  updateScroll()
}
main.addEventListener('wheel', event => {
  if (event.deltaY < 0 && main.scrollTop <= 0 && !event.ctrlKey) void loadEarlier()
}, { passive: true })
let touchY = 0
main.addEventListener('touchstart', event => {
  touchY = event.touches[0].clientY
}, { passive: true })
main.addEventListener('touchmove', event => {
  if (event.touches.length === 1 && main.scrollTop <= 0 && event.touches[0].clientY > touchY + 16) {
    touchY = Infinity
    void loadEarlier()
  }
}, { passive: true })
document.addEventListener('keydown', event => {
  if (dialog.open || main.scrollTop > 0 || event.defaultPrevented) return
  if (event.target !== document.body && event.target !== main) return
  if (['ArrowUp', 'PageUp', 'Home'].includes(event.key)) void loadEarlier()
})
const resize = new ResizeObserver(() => {
  if (jump.hidden && (history || !$('#timeline').hidden) && !conversation.querySelector('details[open]')) bottom()
  else updateScroll()
})
resize.observe(main)
resize.observe(conversation)
icon(jump, 'Latest messages', ArrowDown)
jump.onclick = bottom
