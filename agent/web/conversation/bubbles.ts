import { openHistory } from './history'
import { ArrowUpRight, History, Reply, createElement } from 'lucide'
import { identity } from '../chats/labels'
import type { Row } from '../chats/types'
import { replyTo } from '../composer'
import { button, el } from '../ui'

export type Entry = {
  row: Row
  response: HTMLElement
  header: HTMLElement
}

export function heading(row: Row) {
  const header = el('div', 'source')
  const open = button('', () => openHistory(row.session))
  open.append(...identity(row.session, row, row.text), createElement(ArrowUpRight))
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || open.textContent)
  const reply = button('Reply', () => replyTo(row.session), Reply)
  reply.ariaDescription = open.textContent
  header.append(open, reply)
  return header
}

function swipe(node: HTMLElement, session: string) {
  node.addEventListener('touchstart', event => {
    if (event.touches.length !== 1 || !(event.target instanceof Element) ||
        event.target.closest('button, a, pre, video, audio, table, summary')) return
    const start = event.touches[0]
    node.ontouchend = end => {
      node.ontouchend = null
      const last = end.changedTouches[0]
      if (!end.touches.length && last.clientX - start.clientX > 60 &&
          Math.abs(last.clientY - start.clientY) < 32 && getSelection()?.isCollapsed) replyTo(session)
    }
  }, { passive: true })
}

function bubble(session: string) {
  const node = el('section', 'bubble')
  const earlier = el('details', 'earlier-turns')
  const summary = el('summary')
  summary.append(createElement(History), el('span'))
  earlier.append(summary)
  node.append(earlier)
  swipe(node, session)
  return node
}

export function groupTurns(root: HTMLElement, turns: Entry[], latest: ReadonlyMap<string, string>) {
  const groups: Entry[][] = []
  for (const entry of turns) {
    const group = groups.at(-1)
    if (group && group[0].row.session === entry.row.session) group.push(entry)
    else groups.push([entry])
  }
  const unused = new Set(root.children)
  for (const [index, group] of groups.entries()) {
    const { row, header, response } = group.at(-1)!
    const newest = latest.get(row.session)
    const previous = !!newest && newest !== row.id
    if (previous && !response.classList.contains('previous-turn')) {
      response.querySelector('.prompt:has(+ .prompt-media)')?.removeAttribute('open')
      for (const player of response.querySelectorAll<HTMLMediaElement>('audio, video')) player.pause()
    }
    response.classList.toggle('previous-turn', previous)
    const existing = group[0].response.closest('.bubble')
    const node = existing && unused.delete(existing) ? existing : bubble(row.session)
    const earlier = node.querySelector<HTMLDetailsElement>('.earlier-turns')!
    if (node.firstElementChild !== header) {
      node.querySelector('.source')?.remove()
      node.prepend(header)
    }
    if (node.lastElementChild !== response) {
      earlier.open = false
      node.append(response)
    }
    const count = group.length - 1
    earlier.hidden = !count
    const summary = earlier.querySelector('summary')!
    if (summary.textContent !== String(count)) {
      summary.lastElementChild!.textContent = String(count)
      summary.ariaLabel = summary.title = count + (count === 1 ? ' earlier exchange' : ' earlier exchanges')
    }
    for (let i = 0; i < count; i++) {
      const turn = group[i]
      const child = earlier.children[i + 1]
      if (child !== turn.response) earlier.insertBefore(turn.response, child ?? null)
    }
    if (root.children[index] !== node) root.insertBefore(node, root.children[index] ?? null)
  }
  for (const node of unused) node.remove()
}
