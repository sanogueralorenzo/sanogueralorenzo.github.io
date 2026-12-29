import type { Card } from '../chats/types'
import { bindSelection } from '../composer/input'
import { api } from '../connection'
import { $, button, el } from '../ui'
import { updateScroll } from './scroll'
import { compactCard, showAccounts, type Entry } from './bubbles'

export function olderChats(root: HTMLElement, entries: () => Map<string, Entry>) {
  const main = $('main')
  const edge = el('div')
  const pages = new Map<HTMLElement, string[]>()
  const locations = new Map<string, HTMLElement>()
  const requests = new Map<HTMLElement, { controller: AbortController; done: Promise<void> }>()
  const nearby = new Set<HTMLElement>()
  let cursor: string | null = ''
  const observer = new IntersectionObserver(changes => {
    for (const change of changes) {
      const page = change.target as HTMLElement
      if (!pages.has(page)) continue
      if (change.isIntersecting) {
        nearby.add(page)
        if (!page.childElementCount) void load(page)
      } else {
        nearby.delete(page)
        release(page)
      }
    }
  }, { root: main, rootMargin: '600px 0px' })

  function release(page: HTMLElement) {
    if (nearby.has(page) || page.querySelector('.current, :focus, .swipe-feedback, [inert]')) return
    requests.get(page)?.controller.abort()
    requests.delete(page)
    if (!page.childElementCount) return
    page.style.height = page.getBoundingClientRect().height + 'px'
    for (const session of pages.get(page)!) entries().delete(session)
    page.replaceChildren()
  }

  function forget(session: string) {
    const page = locations.get(session)
    if (!page) return
    locations.delete(session)
    const remaining = pages.get(page)!.filter(key => key !== session)
    if (remaining.length) {
      pages.set(page, remaining)
      return
    }
    requests.get(page)?.controller.abort()
    requests.delete(page)
    observer.unobserve(page)
    nearby.delete(page)
    pages.delete(page)
    page.remove()
  }

  function mount(page: HTMLElement, rows: Card[]) {
    page.style.height = ''
    const cards = rows.map(row => ({ row, node: compactCard(row) }))
    for (const card of cards) {
      entries().set(card.row.session, card)
      locations.set(card.row.session, page)
    }
    showAccounts(cards)
    page.replaceChildren(...cards.map(card => card.node))
    pages.set(page, rows.map(row => row.session))
  }

  function append(row: Card) {
    entries().get(row.session)?.node.remove()
    const last = root.children[pages.size - 1] as HTMLElement | undefined
    const keys = last && pages.get(last)
    if (last && keys && keys.length < 10 && last.querySelector('.bubble') && !requests.has(last)) {
      const node = compactCard(row)
      entries().set(row.session, { row, node })
      locations.set(row.session, last)
      pages.set(last, [...keys, row.session])
      last.append(node)
      return
    }
    const page = el('div', 'session-page')
    root.insertBefore(page, root.children[pages.size] ?? null)
    mount(page, [row])
    observer.observe(page)
  }

  root.addEventListener('archived', event => {
    const key = (event as CustomEvent<string>).detail
    entries().get(key)?.node.remove()
    entries().delete(key)
    forget(key)
  })
  root.addEventListener('restored', event => {
    const row = (event as CustomEvent<Card>).detail
    if (!entries().has(row.session)) append(row)
  })

  function load(target: HTMLElement) {
    const pending = requests.get(target)
    if (pending) return pending.done
    const controller = new AbortController()
    const done = fetchPage(target, controller.signal).finally(() => {
      if (controller.signal.aborted) return
      requests.delete(target)
      if (target === edge && !edge.childElementCount) check()
    })
    requests.set(target, { controller, done })
    return done
  }

  async function fetchPage(target: HTMLElement, signal: AbortSignal) {
    const sessions = pages.get(target)
    try {
      const result = await api('older', sessions ? { sessions } : { before: cursor }, signal)
      if (signal.aborted) return
      if (sessions) {
        const rows = result.items.filter(row => locations.get(row.session) === target)
        for (const key of sessions) if (!rows.some(row => row.session === key)) forget(key)
        if (rows.length) mount(target, rows)
      } else {
        const rows = result.items.filter(row => !locations.has(row.session) && !entries().has(row.session))
        cursor = result.next === cursor ? null : result.next
        edge.replaceChildren()
        if (rows.length) {
          const page = el('div', 'session-page')
          const anchor = root.firstElementChild
          if (!anchor) return
          const top = anchor.getBoundingClientRect().top
          mount(page, rows.reverse())
          root.prepend(page)
          main.scrollTop += anchor.getBoundingClientRect().top - top
          observer.observe(page)
          updateScroll()
        }
      }
    } catch {
      if (!signal.aborted) target.replaceChildren(button('Retry loading chats', () => load(target)))
    }
  }

  function check() {
    if (cursor === null || root.hidden || !root.childElementCount || edge.childElementCount) return
    if (main.scrollTop < 160 && (main.scrollTop === 0 || !$('#jump').hidden)) void load(edge)
  }

  bindSelection((card, up) => {
    const sibling = up ? 'previousElementSibling' : 'nextElementSibling'
    const page = card.closest('.session-page')
    const next = card[sibling] ?? page?.[sibling]
    if (!next) {
      if (!up || cursor === null) return null
      return load(edge).then(() => (page ?? card).previousElementSibling?.lastElementChild ?? null)
    }
    if (!next.classList.contains('session-page')) return next
    const child = up ? 'lastElementChild' : 'firstElementChild'
    return next[child] ?? load(next as HTMLElement).then(() => next[child])
  })

  root.before(edge)
  main.addEventListener('scroll', check, { passive: true })
  new ResizeObserver(check).observe(main)
  return { check, append, forget, release, locations, get count() { return pages.size } }
}
