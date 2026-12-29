import { ArrowLeft, createElement } from 'lucide'
import type { Row } from '../chats/types'
import { api } from '../connection'
import { $, button, el } from '../ui'
import { historyHeading } from './bubbles'
import { message } from './messages'
import { updateProgress } from './progress'

export const historyDialog = $<HTMLDialogElement>('#history')
const list = $('#exchanges')
const past = $('#past')
const latest = $('#latest')
const back = $('#close-history')
const edge = el('div', 'history-edge')
const observer = new IntersectionObserver(entries => {
  if (entries.some(entry => entry.isIntersecting)) void loadEarlier()
}, { root: list, rootMargin: '240px 0px 0px' })

let page: { before: string; controller: AbortController } | undefined

function reset() {
  observer.disconnect()
  page?.controller.abort()
  page = undefined
  edge.ariaBusy = 'false'
  edge.replaceChildren()
  past.replaceChildren()
}

export function openHistory(row: Row) {
  $('#compose textarea').blur()
  historyDialog.dataset.session = row.session
  historyDialog.prepend($('#toast'))
  historyDialog.showModal()
  renderHistory(row)
}

back.prepend(createElement(ArrowLeft))
back.onclick = () => historyDialog.close()
historyDialog.addEventListener('beforetoggle', event => {
  if (event.newState !== 'closed') return
  reset()
  latest.replaceChildren()
  $('footer').prepend($('#toast'))
})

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
    const anchor = edge.nextElementSibling ?? latest
    const top = anchor.getBoundingClientRect().top
    edge.after(...items.map(row => message(row, { parent: parents.get(row.parent), readOnly: true })))
    if (more && items.length && items[0].id !== request.before) {
      page = { ...request, before: items[0].id }
      observer.observe(edge)
    } else {
      page = undefined
      edge.remove()
    }
    list.scrollTop += anchor.getBoundingClientRect().top - top
  } catch {
    if (request === page) edge.append(button('Retry loading history', loadEarlier))
  } finally {
    if (!request.controller.signal.aborted) edge.ariaBusy = 'false'
  }
}

export function renderHistory(row?: Row, previous?: Row, progress = false) {
  if (!row || row.session !== historyDialog.dataset.session) return historyDialog.close()
  const article = latest.querySelector('article')
  const changed = !article || previous?.id !== row.id
  const follow = !article || list.scrollHeight - list.scrollTop - list.clientHeight <= 2
  if (changed) {
    if (article && previous?.id === row.previous && previous.state !== 'working' && previous.state !== 'reconnecting') {
      article.querySelector(':scope > .source')?.remove()
      past.append(article)
    } else {
      reset()
      if (row.earlier) {
        past.append(edge)
        page = { before: row.id, controller: new AbortController() }
        void loadEarlier()
      }
    }
  }
  if (changed || !progress || !updateProgress(article, row)) {
    const node = message(row, { readOnly: true, previous, article: changed ? undefined : article })
    node.prepend(historyHeading(row))
    if (changed) latest.replaceChildren(node)
  }
  if (follow) {
    list.scrollTop = list.scrollHeight
    if (changed || previous?.state !== row.state) list.scrollTop = Math.min(list.scrollTop, latest.offsetTop)
  }
}
