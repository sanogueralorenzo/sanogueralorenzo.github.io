import { openHistory } from './history'
import { ArrowUpRight, History, Reply, createElement } from 'lucide'
import { identity } from '../chats/labels'
import type { Row } from '../chats/types'
import { replyTo, selectedSession } from '../composer'
import { isUnread } from '../chats/unread'
import { previewReply } from './replies'
import { button, el } from '../ui'

export type Entry = {
  row: Row
  response: HTMLElement
  header?: HTMLElement
}

function heading(row: Row, current: boolean) {
  const header = el('div', 'source')
  const open = button('', () => openHistory(row.session))
  const prompt = current || row.state !== 'ready' ? row.text : undefined
  open.append(...identity(row.session, row, prompt), createElement(ArrowUpRight))
  open.ariaHasPopup = 'dialog'
  open.title = 'Chat history · ' + (row.title || open.textContent)
  const reply = button('Reply', () => replyTo(row.session), Reply)
  reply.ariaDescription = open.textContent
  const status = el('span', 'card-status')
  status.setAttribute('role', 'img')
  status.hidden = true
  open.append(status)
  header.append(open, reply)
  return header
}

function showHeading(node: Element, entry: Entry, current: boolean, previous: boolean) {
  const { row } = entry
  if (!entry.header || node.classList.contains('current') !== current) entry.header = heading(row, current)
  const header = entry.header
  node.classList.toggle('current', current)
  node.ariaCurrent = String(current)
  const status = header.querySelector<HTMLElement>('.card-status')!
  const working = row.state === 'working' || row.state === 'reconnecting'
  status.hidden = current || previous || (!working && !isUnread(row.session, row.unread))
  status.classList.toggle('busy', working)
  status.ariaLabel = status.title = working ? 'Working' : 'Unread'
  if (node.firstElementChild !== header) {
    node.querySelector('.source')?.remove()
    node.prepend(header)
  }
}

function selectable(event: Event) {
  return event.target instanceof Element &&
    !event.target.closest('button, a, pre, video, audio, table, summary, input, [role=button], .inline-media')
}

function bindSelection(node: HTMLElement, session: string) {
  node.onclick = event => {
    if (selectedSession() === session || !selectable(event) || !getSelection()?.isCollapsed) return
    replyTo(session, { focus: false })
  }
  node.addEventListener('touchstart', event => {
    if (event.touches.length !== 1 || !selectable(event)) return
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
  bindSelection(node, session)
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
  const selected = selectedSession()
  for (const [index, group] of groups.entries()) {
    const entry = group.at(-1)!
    const { row, response } = entry
    const newest = latest.get(row.session)
    const previous = !!newest && newest !== row.id
    const current = !previous && selected === row.session
    if (previous && !response.classList.contains('previous-turn')) {
      response.querySelector('.prompt:has(+ .prompt-media)')?.removeAttribute('open')
      for (const player of response.querySelectorAll<HTMLMediaElement>('audio, video')) player.pause()
    }
    response.classList.toggle('previous-turn', previous)
    const existing = group[0].response.closest('.bubble')
    const node = existing && unused.delete(existing) ? existing : bubble(row.session)
    showHeading(node, entry, current, previous)
    previewReply(response, current, previous)
    const earlier = node.querySelector<HTMLDetailsElement>('.earlier-turns')!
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
