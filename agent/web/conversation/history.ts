import type { Row } from '../chats/types'
import { api } from '../connection'
import { $, button, el } from '../ui'
import { message } from './messages'
import { updateScroll } from './scroll'

const main = $('main')
const past = $('#past')
const edge = el('div', 'history-edge')
const observer = new IntersectionObserver(entries => {
  if (entries.some(entry => entry.isIntersecting)) void loadEarlier()
}, { root: main, rootMargin: '240px 0px 0px' })

let page: { before: string; controller: AbortController } | undefined

export function historySession() {
  return past.dataset.session
}

function reset() {
  observer.disconnect()
  page?.controller.abort()
  page = undefined
  edge.ariaBusy = 'false'
  edge.replaceChildren()
  past.replaceChildren()
}

export function setHistory(session?: string) {
  if (session === historySession()) return
  reset()
  if (session) past.dataset.session = session
  else delete past.dataset.session
  past.hidden = !session
  $('#conversation').ariaLabel = session ? 'Chat history' : 'All chats'
}

function exchange(row: Row, parent?: Row, existing?: HTMLElement) {
  const article = message(row, { parent, readOnly: true, article: existing, previous: existing ? row : undefined })
  article.className = 'bubble'
  return article
}

async function loadEarlier() {
  const request = page
  if (!request || edge.ariaBusy === 'true') return
  observer.disconnect()
  edge.ariaBusy = 'true'
  edge.replaceChildren()
  try {
    const { items, more } = await api('history', { before: request.before, limit: 10 }, request.controller.signal)
    if (page !== request) return
    const parents = new Map(items.map(row => [row.id, row]))
    const anchor = edge.nextElementSibling ?? $('#timeline')
    const top = anchor.getBoundingClientRect().top
    edge.after(...items.map(row => exchange(row, parents.get(row.parent))))
    if (more && items.length && items[0].id !== request.before) {
      page = { ...request, before: items[0].id }
      observer.observe(edge)
    } else {
      page = undefined
      edge.remove()
    }
    main.scrollTop += anchor.getBoundingClientRect().top - top
    updateScroll()
  } catch {
    if (request === page) edge.append(button('Retry loading history', loadEarlier))
  } finally {
    if (!request.controller.signal.aborted) edge.ariaBusy = 'false'
  }
}

export function renderHistory(current: Row, previous?: Row) {
  if (current.session !== historySession()) return
  if (past.childElementCount && previous?.id === current.id) return
  if (previous && previous.id === current.previous && previous.session === current.session &&
      previous.state !== 'working' && previous.state !== 'reconnecting') {
    past.append(exchange(previous, undefined, document.getElementById('m-' + previous.id) ?? undefined))
    return
  }
  reset()
  if (!current.earlier) return
  past.append(edge)
  page = { before: current.id, controller: new AbortController() }
  void loadEarlier()
}
