import { Archive, ChevronRight, PinOff, Plus, Search, SquarePen, createElement } from 'lucide'
import { archivedChats } from '../conversation/archive'
import { api } from '../connection'
import { newChat } from '../composer'
import type { Chats, ChangePin, Shortcut } from './types'
import { age, draftShortcuts, shortcut, type Chat } from './shortcuts'
import { $, button, dialog, el, sheet, toast } from '../ui'
import { projectLabel } from './labels'
import { isUnread } from './unread'
import { pickDestination } from './destinations'

export type Directory = { items: readonly Chat[]; incomplete: boolean }

function indexChats({ rows, current, pins, destinations }: Chats, cutoff: number, items: readonly Chat[] = []) {
  const chats = new Map(items.map(item => [item.key, item]))
  for (const pin of pins) if (!chats.has(pin.key)) chats.set(pin.key, pin)
  if (current) {
    const { session: key, title, project, configuredProject, created, unread } = current
    chats.set(key, { key, title, project, configuredProject, updated: created, unread })
  }
  for (const row of rows) {
    const chat = chats.get(row.session)
    if (chat) chats.set(row.session, {
      ...chat, updated: Math.max(row.created, chat.updated), unread: row.unread, working: row.state === 'working',
    })
  }
  const pinned = pins.map(pin => chats.get(pin.key)!)
  for (const pin of pins) chats.delete(pin.key)
  const groups = new Map<string, Chat[]>()
  const projects = new Set<string>()
  const sorted = [...chats.values()].sort((a, b) => b.updated - a.updated)
  for (const chat of sorted) {
    const project = chat.configuredProject || chat.project === '~' ? chat.project : ''
    if (project && chat.updated > cutoff) projects.add(project)
    const group = groups.get(project)
    if (group) group.push(chat)
    else groups.set(project, [chat])
  }
  for (const project of destinations?.projects || []) projects.add(project)
  projects.add('')
  return { pinned, groups, projects }
}

export function openChats(read: () => Chats, change: ChangePin) {
  $('#switch-chat').focus({ preventScroll: true })
  const list = el('div', 'chat-list')
  const search = el('input', 'search')
  search.type = 'search'
  search.placeholder = 'Search chats'
  search.setAttribute('aria-label', search.placeholder)
  const field = el('label', 'chat-search')
  field.append(createElement(Search), search)
  const cutoff = Date.now() - 12 * 60 * 60 * 1000
  const expanded = new Set<string>()
  const limits = new Map<string, number>()
  const requests = new AbortController()
  let index: ReturnType<typeof indexChats>
  let directory: (Directory & { full: boolean }) | undefined
  let requestedAll = false

  async function load(since: number) {
    const data = await api('directory', { since }, requests.signal)
      .catch(() => ({ items: [], incomplete: true }))
    if (requests.signal.aborted || directory?.full) return
    directory = { ...data, full: since === 0 }
    refreshList()
  }
  function loadAll() {
    if (requestedAll) return
    requestedAll = true
    void load(0)
  }
  search.oninput = () => {
    limits.clear()
    if (search.value.trim()) loadAll()
    list.scrollTop = 0
    render(true)
  }

  search.onkeydown = list.onkeydown = event => {
    if (event.isComposing) return
    if (event.key === 'Enter' && event.target === search && search.value.trim()) {
      event.preventDefault()
      list.querySelector<HTMLButtonElement>('.thread-button')?.click()
    }
    if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') return
    const choices = [search, ...list.querySelectorAll<HTMLButtonElement>('.thread-button')]
    const index = choices.findIndex(item => item === event.target)
    if (index < 0) return
    event.preventDefault()
    choices[index + (event.key === 'ArrowUp' ? -1 : 1)]?.focus()
  }

  function backToChats() {
    const scroll = list.scrollTop
    const trigger = document.activeElement
    return () => {
      show()
      list.scrollTop = scroll
      if (trigger instanceof HTMLButtonElement && trigger.isConnected) trigger.focus({ preventScroll: true })
    }
  }

  function create(project?: string) {
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    pickDestination(destinations, newChat, backToChats(), project)
  }

  function folder(project: string, items: Chat[], searching: boolean, reuse?: Map<string, HTMLButtonElement>) {
    const { current } = read()
    const group = el('section', 'chat-folder')
    const header = el('div', 'folder-header')
    const label = project ? projectLabel(project) : 'Other folders'
    const open = expanded.has(project)
    const limit = open || searching ? limits.get(project) ?? 30 : 3
    if (searching) header.append(el('h3', '', label))
    else {
      const toggle = button('', () => {
        if (open) {
          expanded.delete(project)
          limits.delete(project)
        } else {
          expanded.add(project)
          loadAll()
        }
        render()
      })
      toggle.dataset.focusKey = 'folder:' + project
      toggle.ariaExpanded = String(open)
      toggle.append(createElement(ChevronRight), el('span', '', label))
      if (items.some((item, i) => i >= limit && item.key !== current?.session && isUnread(item.key, item.unread))) {
        toggle.append(el('span', 'unread-dot'))
        toggle.ariaDescription = 'Unread replies'
      }
      header.append(toggle)
    }
    if (project && !searching) {
      const add = button('New chat in ' + label, () => create(project), Plus)
      add.dataset.focusKey = 'new:' + project
      header.append(add)
    }
    group.append(header)
    for (const chat of items.slice(0, limit)) {
      const row = reuse?.get('chat:' + chat.key)
      group.append(row ?? shortcut(project ? { ...chat, project: '' } : chat, current))
    }
    if ((open || searching) && items.length > limit) {
      group.append(button('Show more', () => {
        limits.set(project, limit + 30)
        render()
      }))
    }
    if (open && !searching && !items.length && directory?.full && !directory.incomplete)
      group.append(el('p', '', 'No chats'))
    list.append(group)
  }

  function render(filtering = false) {
    const { current } = read()
    const scroll = filtering ? 0 : list.scrollTop
    const focused = list.querySelector<HTMLElement>(':focus')?.dataset.focusKey
    const query = search.value.trim().toLowerCase()
    const matches = (item: Shortcut) =>
      !query || (item.title + ' ' + projectLabel(item.project)).toLowerCase().includes(query)
    const reuse = filtering && query
      ? new Map(Array.from(list.querySelectorAll<HTMLButtonElement>('.chat-folder .thread-button'),
          button => [button.dataset.focusKey!, button]))
      : undefined
    list.replaceChildren()
    if (!query) list.append(...draftShortcuts())
    const pinned = index.pinned.filter(matches)
    if (pinned.length) list.append(el('h3', '', 'Pinned'))
    for (const chat of pinned) {
      const row = el('div', 'pinned')
      row.append(shortcut(chat, current), button('Unpin conversation', () => change(chat.key, false), PinOff))
      list.append(row)
    }
    const recent = (chat: Chat) => chat.updated > cutoff || chat.key === current?.session || isUnread(chat.key, chat.unread)
    for (const project of index.projects) {
      const chats = index.groups.get(project) || []
      if (query) {
        const results = chats.filter(matches)
        if (results.length) folder(project, results, true, reuse)
      } else folder(project, expanded.has(project) ? chats : chats.filter(recent), false)
    }
    if (!query) list.append(button('Archived chats', () => archivedChats(backToChats()), Archive, true))
    if (directory?.incomplete) list.append(el('p', '', 'Some chats are unavailable.'))
    else if (directory?.full && !list.childElementCount) list.append(el('p', '', 'No matching chats'))
    if (scroll) list.scrollTop = scroll
    if (focused) list.querySelector<HTMLElement>('[data-focus-key="' + CSS.escape(focused) + '"]')?.focus({ preventScroll: true })
  }

  const createChat = button('New chat', () => create(), SquarePen)
  function show() {
    const title = sheet('Chats', list)
    title.lastElementChild!.before(field, createChat)
    search.focus({ preventScroll: true })
  }
  function refreshList() {
    index = indexChats(read(), cutoff, directory?.items)
    render()
  }
  refreshList()
  show()
  const timer = window.setInterval(() => {
    for (const time of list.querySelectorAll('time')) time.textContent = age(Date.parse(time.dateTime))
  }, 30000)
  dialog.addEventListener('beforetoggle', () => {
    requests.abort()
    clearInterval(timer)
  }, { once: true })
  void load(cutoff)
  return refreshList
}
