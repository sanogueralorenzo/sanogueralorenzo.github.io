import { isActive, type Card } from '../chats/types'
import { isUnread } from '../chats/unread'
import { bindSelection } from '../composer/input'
import { api } from '../connection'
import { $, button, el } from '../ui'
import { updateScroll } from './scroll'
import { compactCard, showAccounts, summary, type Entry } from './bubbles'

type Page = { keys: string[]; height: number; node?: HTMLElement }

export function olderChats(root: HTMLElement, entries: () => Map<string, Entry>) {
  const main = $('main')
  const edge = el('div')
  const pages: Page[] = []
  const locations = new Map<string, Page>()
  const requests = new Map<Page | null, { controller: AbortController; done: Promise<void> }>()
  const cache = new Map<Page, { rows: Card[]; expires: number }>()
  let blocks: HTMLElement[] = []
  let cursor: string | null = ''
  let frame = 0

  function layout() {
    const gaps = blocks.filter(node => node.classList.contains('session-gap'))
    const next: HTMLElement[] = []
    let height = 0
    function gap() {
      if (!height) return
      const node = gaps.shift() ?? el('div', 'session-gap')
      node.style.height = height + 'px'
      next.push(node)
      height = 0
    }
    for (const page of pages) {
      if (page.node) {
        gap()
        next.push(page.node)
      } else height += page.height
    }
    gap()
    for (const old of blocks) if (!next.includes(old)) old.remove()
    next.forEach((node, i) => {
      if (root.children[i] !== node) root.insertBefore(node, root.children[i] ?? null)
    })
    blocks = next
  }

  function cancel(page: Page) {
    requests.get(page)?.controller.abort()
    requests.delete(page)
  }

  function release(page: Page) {
    cancel(page)
    if (!page.node || page.node.querySelector('.current, :focus, .swipe-feedback, [inert]')) return
    const rows = page.keys.map(key => entries().get(key)?.row)
    if (rows.every((row): row is Card => !!row && !isActive(row) && !isUnread(row))) {
      cache.set(page, { rows: rows.map(summary), expires: Date.now() + 60_000 })
      if (cache.size > 8) cache.delete(cache.keys().next().value!)
    }
    for (const key of page.keys) entries().delete(key)
    page.node = undefined
  }

  function forget(session: string) {
    const page = locations.get(session)
    if (!page) return
    locations.delete(session)
    cache.delete(page)
    page.keys = page.keys.filter(key => key !== session)
    if (page.keys.length) return
    cancel(page)
    pages.splice(pages.indexOf(page), 1)
    layout()
  }

  function mount(page: Page, rows: Card[]) {
    const cards = rows.map(row => ({ row, node: compactCard(row) }))
    for (const card of cards) {
      entries().set(card.row.session, card)
      locations.set(card.row.session, page)
    }
    showAccounts(cards)
    page.node = el('div', 'session-page')
    page.node.append(...cards.map(card => card.node))
    page.keys = rows.map(row => row.session)
  }

  function append(row: Card) {
    entries().get(row.session)?.node.remove()
    const last = pages.at(-1)
    if (last?.node?.querySelector('.bubble') && last.keys.length < 10) {
      const node = compactCard(row)
      entries().set(row.session, { row, node })
      locations.set(row.session, last)
      last.keys.push(row.session)
      last.node.append(node)
    } else {
      const page = { keys: [], height: 0 }
      pages.push(page)
      mount(page, [row])
      layout()
    }
    check()
  }

  root.addEventListener('archived', event => {
    const key = (event as CustomEvent<string>).detail
    entries().get(key)?.node.remove()
    entries().delete(key)
    forget(key)
  })
  root.addEventListener('restored', event => {
    const row = (event as CustomEvent<Card>).detail
    if (!locations.has(row.session) && !entries().has(row.session)) append(summary(row))
  })

  function load(page: Page | null) {
    const pending = requests.get(page)
    if (pending) return pending.done
    const controller = new AbortController()
    const done = fetchPage(page, controller.signal).finally(() => {
      if (controller.signal.aborted) return
      requests.delete(page)
      check()
    })
    requests.set(page, { controller, done })
    return done
  }

  async function fetchPage(page: Page | null, signal: AbortSignal) {
    try {
      const result = await api('older', page ? { sessions: page.keys } : { before: cursor }, signal)
      if (signal.aborted) return
      if (page) {
        const rows = result.items.filter(row => locations.get(row.session) === page)
        for (const key of page.keys) if (!rows.some(row => row.session === key)) forget(key)
        if (rows.length) mount(page, rows)
        layout()
      } else {
        const rows = result.items.filter(row => !locations.has(row.session) && !entries().has(row.session))
        cursor = result.next === cursor ? null : result.next
        edge.replaceChildren()
        if (rows.length) {
          const bottom = root.getBoundingClientRect().bottom
          const first = { keys: [], height: 0 }
          pages.unshift(first)
          mount(first, rows.reverse())
          layout()
          main.scrollTop += root.getBoundingClientRect().bottom - bottom
          updateScroll()
        }
      }
    } catch {
      if (signal.aborted) return
      const retry = button('Retry loading chats', () => load(page))
      if (page) {
        page.node = el('div', 'session-page')
        page.node.style.height = page.height + 'px'
        page.node.append(retry)
        layout()
      } else edge.replaceChildren(retry)
    }
  }

  function restore(page: Page) {
    const cached = cache.get(page)
    cache.delete(page)
    if (!cached || cached.expires <= Date.now()) return load(page)
    mount(page, cached.rows)
  }

  function refresh() {
    frame = 0
    if (root.hidden || !root.childElementCount) return
    const top = main.getBoundingClientRect().top - root.getBoundingClientRect().top
    const bottom = top + main.clientHeight
    let y = 0
    let changed = false
    for (const page of pages) {
      const node = page.node
      if (node) page.height = node.getBoundingClientRect().height
      if (y + page.height < top - 600 || y > bottom + 600) {
        if (node || requests.has(page)) release(page)
      } else if (!node) void restore(page)
      if (node !== page.node) changed = true
      y += page.height
    }
    if (changed) layout()
    if (cursor === null || edge.childElementCount) return
    if (main.scrollTop < 160 && (main.scrollTop === 0 || !$('#jump').hidden)) void load(null)
  }

  function check() {
    if (!frame) frame = requestAnimationFrame(refresh)
  }

  bindSelection((card, up) => {
    const sibling = up ? card.previousElementSibling : card.nextElementSibling
    if (sibling?.classList.contains('bubble')) return sibling
    const index = card.parentElement === root ? pages.length : pages.findIndex(p => p.node === card.parentElement)
    const next = index + (up ? -1 : 1)
    if (next < 0) {
      if (cursor === null) return null
      const first = pages[0]
      return load(null).then(() => pages[0] === first ? null : pages[0]?.node?.lastElementChild ?? null)
    }
    if (next >= pages.length) return index === pages.length ? null : root.children[blocks.length] ?? null
    const page = pages[next]
    const child = up ? 'lastElementChild' : 'firstElementChild'
    if (page.node) return page.node[child]
    const pending = restore(page)
    if (pending) return pending.then(() => page.node?.[child] ?? null)
    layout()
    return page.node?.[child] ?? null
  })

  root.before(edge)
  main.addEventListener('scroll', check, { passive: true })
  const resize = new ResizeObserver(check)
  resize.observe(main)
  resize.observe(root)
  return { check, append, forget, locations, get count() { return blocks.length } }
}
