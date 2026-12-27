import { ChevronRight, CircleAlert, Clock3, Pencil, PinOff, Plus, Search, SquarePen, createElement } from 'lucide'
import { api, type Row, type Shortcut } from '../connection'
import { selectChat } from '../composer'
import { hasDraft } from '../composer/drafts'
import { $, button, dialog, el, sheet, toast } from '../ui'
import { projectLabel, threadButton } from './labels'
import { isUnread } from './unread'
import { pickDestination } from './newChat'
import type { Chats, ChangePin } from './index'

type Chat = Shortcut & { configuredProject?: boolean; live?: Row }
type Directory = { items: Chat[]; incomplete: boolean }

function age(updated: number) {
  const minutes = Math.floor((Date.now() - updated) / 60000)
  if (minutes < 1) return 'now'
  if (minutes < 60) return minutes + 'm'
  if (minutes < 1440) return Math.floor(minutes / 60) + 'h'
  return Math.floor(minutes / 1440) + 'd'
}

function shortcut(item: Chat, current: Row | undefined, select: (item: Chat) => Promise<void>) {
  const { live } = item
  const open = threadButton(item.key, item, () => select(item))
  open.dataset.focusKey = 'chat:' + item.key
  if (item.key === current?.session) open.setAttribute('aria-current', 'true')
  const meta = el('small', 'chat-meta')
  if (current?.session !== item.key && isUnread(item.key, item.unread)) {
    const dot = el('span', 'unread-dot')
    dot.setAttribute('role', 'img')
    dot.setAttribute('aria-label', 'Unread')
    meta.append(dot)
  }
  const state = live?.approval ? 'Needs approval' : live?.state === 'working' ? 'Working' : hasDraft(item.key) ? 'Draft' : ''
  if (state) {
    const mark = createElement(state === 'Working' ? Clock3 : state === 'Draft' ? Pencil : CircleAlert)
    mark.removeAttribute('aria-hidden')
    mark.setAttribute('role', 'img')
    mark.setAttribute('aria-label', state)
    meta.title = state
    meta.append(mark)
  }
  if (item.updated) {
    const time = el('time', '', age(item.updated))
    const date = new Date(item.updated)
    time.dateTime = date.toISOString()
    time.title = date.toLocaleString()
    meta.append(time)
  }
  open.append(meta)
  return open
}

function indexChats({ rows, pins, destinations }: Chats, cutoff: number, items: Chat[] = []) {
  const chats = new Map(items.map(item => [item.key, item]))
  for (const row of rows) {
    const updated = Math.max(row.created, chats.get(row.session)?.updated || 0)
    const { session: key, title, project, configuredProject, unread } = row
    chats.set(key, { key, title, project, configuredProject, unread, updated, live: row })
  }
  const pinned = pins.map(pin => chats.get(pin.key) || pin)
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
  let opening: AbortController | undefined
  let index: ReturnType<typeof indexChats>
  let directory: (Directory & { full: boolean }) | undefined
  let fullRequest: Promise<void> | undefined

  async function select({ key, live }: Chat) {
    opening?.abort()
    const controller = new AbortController()
    opening = controller
    const { signal } = controller
    try {
      const chat = live || await api('chat', { key }, signal)
      if (signal.aborted || !dialog.open || !list.isConnected) return
      dialog.close()
      selectChat(chat)
    } catch (error) {
      if (!signal.aborted) throw error
    }
  }

  async function load(since: number) {
    const data: Directory = await api('directory', { since }, requests.signal)
      .catch(() => ({ items: [], incomplete: true }))
    if (requests.signal.aborted || directory?.full) return
    directory = { ...data, full: since === 0 }
    refreshList()
  }
  function loadAll() {
    fullRequest ??= load(0)
  }
  search.oninput = () => {
    opening?.abort()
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

  function create(project?: string) {
    opening?.abort()
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    const scroll = list.scrollTop
    const trigger = document.activeElement
    pickDestination(destinations, () => {
      show()
      list.scrollTop = scroll
      if (trigger instanceof HTMLButtonElement && trigger.isConnected) trigger.focus({ preventScroll: true })
    }, project)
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
      group.append(row ?? shortcut(project ? { ...chat, project: '' } : chat, current, select))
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
    for (const chat of index.pinned) {
      if (!matches(chat)) continue
      if (!list.childElementCount) list.append(el('h3', '', 'Pinned'))
      const row = el('div', 'pinned')
      row.append(shortcut(chat, current, select), button('Unpin conversation', () => change(chat.key, false), PinOff))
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
    if (directory?.incomplete) list.append(el('p', '', 'Some chats are unavailable.'))
    else if (directory?.full && !list.childElementCount) list.append(el('p', '', 'No matching chats'))
    if (scroll) list.scrollTop = scroll
    if (focused) list.querySelector<HTMLElement>('[data-focus-key="' + CSS.escape(focused) + '"]')?.focus({ preventScroll: true })
  }

  const newChat = button('New chat', () => create(), SquarePen)
  function show() {
    const title = sheet('Chats', list)
    title.lastElementChild!.before(field, newChat)
    if (matchMedia('(pointer: fine)').matches) search.focus({ preventScroll: true })
  }
  let previous = ''
  function refreshList() {
    const state = read()
    const { rows, current, pins, destinations } = state
    const activity = rows.map(r => [r.id, r.title, r.project, r.state, !!r.approval, isUnread(r.session, r.unread), hasDraft(r.session)])
    const signature = JSON.stringify([directory?.full, destinations?.projects, pins, current?.session, activity])
    if (signature === previous) return
    previous = signature
    index = indexChats(state, cutoff, directory?.items)
    render()
  }
  refreshList()
  show()
  const timer = window.setInterval(() => {
    for (const time of list.querySelectorAll('time')) time.textContent = age(Date.parse(time.dateTime))
  }, 30000)
  dialog.addEventListener('close', () => {
    opening?.abort()
    requests.abort()
    clearInterval(timer)
  }, { once: true })
  void load(cutoff)
  return refreshList
}
