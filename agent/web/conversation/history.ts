import { Reply, X, createElement } from 'lucide'
import { identity } from '../chats/labels'
import type { Row } from '../chats/types'
import { markVisibleRead } from '../chats/unread'
import { replyTo } from '../composer'
import { currentDraft } from '../composer/drafts'
import { api } from '../connection'
import { $, el, icon, toast } from '../ui'
import { message, sameAnswer } from './messages'
import { updateProgress } from './progress'

export const historyDialog = $<HTMLDialogElement>('#history')
const title = $('#history-title')
const list = $('#exchanges')
const past = $('#past')
const latest = $('#latest')
const earlier = $<HTMLButtonElement>('#earlier')
const close = $('#close-history')
const reply = $<HTMLButtonElement>('#reply-history')

export function openHistory(session: string) {
  if (historySession() === session) return
  if (historyDialog.open) historyDialog.close()
  $('#compose textarea').blur()
  historyDialog.prepend($('#toast'))
  historyDialog.dataset.session = session
  title.textContent = 'Chat history'
  latest.replaceChildren(el('div', 'pending'))
  earlier.hidden = true
  reply.disabled = true
  historyDialog.showModal()
}

export function historySession() {
  return historyDialog.open ? historyDialog.dataset.session : undefined
}

icon(close, 'Close', X)
close.onclick = () => historyDialog.close()
reply.prepend(createElement(Reply))
reply.onclick = () => {
  const session = historySession()
  if (!session || currentDraft().sending || $('#compose').hidden) return toast('Finish the current action before replying.')
  historyDialog.close()
  replyTo(session)
}

let page: { before: string; controller: AbortController } | undefined
function reset() {
  page?.controller.abort()
  page = undefined
  past.replaceChildren()
  earlier.hidden = true
}
historyDialog.addEventListener('beforetoggle', event => {
  if (event.newState !== 'closed') return
  reset()
  latest.replaceChildren()
  $('footer').prepend($('#toast'))
})

async function loadEarlier() {
  const request = page
  if (!request || earlier.disabled) return
  earlier.disabled = true
  try {
    const limit = past.childElementCount ? undefined : 2
    const { items, more } = await api('history', { before: request.before, limit }, request.controller.signal)
    if (request !== page) return
    const parents = new Map(items.map(row => [row.id, row]))
    const anchor = past.firstElementChild || latest
    const offset = anchor.getBoundingClientRect().top
    past.prepend(...items.map(row => message(row, { parent: parents.get(row.parent), readOnly: true })))
    earlier.hidden = !more || !items.length
    if (items.length) request.before = items[0].id
    list.scrollTop += anchor.getBoundingClientRect().top - offset
  } catch (error) {
    if (request === page) toast(error)
  } finally {
    if (request === page) earlier.disabled = false
  }
}

earlier.onclick = loadEarlier
list.onscroll = () => {
  if (list.scrollTop < 120 && !earlier.hidden) void loadEarlier()
}

export function renderHistory(row: Row | undefined, previous?: Row, progress = false) {
  if (!row) {
    latest.replaceChildren(el('p', 'error', 'Could not open this chat. Close and try again.'))
    return
  }
  if (row.session !== historySession()) return
  const article = latest.querySelector('article')
  const changed = !article || previous?.id !== row.id
  const follow = !article || list.scrollHeight - list.scrollTop - list.clientHeight <= 2
  if (changed) {
    if (article && previous && row.previous === previous.id) past.append(article)
    else {
      reset()
      earlier.disabled = false
      earlier.hidden = !row.earlier
      page = { before: row.id, controller: new AbortController() }
    }
  }
  if (!progress || !article || !updateProgress(article, row)) {
    title.replaceChildren(...identity(row.session, row))
    const node = message(row, {
      readOnly: true,
      parent: previous?.id === row.parent ? previous : undefined,
      previous: changed ? undefined : article,
      sameAnswer: !changed && sameAnswer(row, previous),
    })
    if (changed) latest.replaceChildren(node)
  }
  reply.disabled = false
  if (follow) {
    list.scrollTop = list.scrollHeight
    if (changed || previous?.state !== row.state) list.scrollTop = Math.min(list.scrollTop, latest.offsetTop)
  }
  if (changed && !past.childElementCount && !earlier.hidden) void loadEarlier()
  markVisibleRead(row)
}
