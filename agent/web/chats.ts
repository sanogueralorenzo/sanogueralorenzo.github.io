import { ArrowLeft, ChevronRight, CircleAlert, Clock3, createElement, Folder, LayoutGrid, MessagesSquare, Paperclip, Pencil, Pin, PinOff, Plus } from 'lucide'
import { api, type Destinations, type Row, type Shortcut } from './connection'
import { attachmentBar, call, newChatRoute, selectChat } from './composer'
import { hasDraft } from './drafts'
import { isUnread, updateUnread } from './unread'
import { pickDestination } from './newChat'
import { $, button, dialog, el, icon, mobile, projectLabel, sheet, threadButton, threadLabel, toast } from './ui'

const thread = $('#thread')
const switchChat = $<HTMLButtonElement>('#switch-chat')
const menu = $('#chat-actions')
const chatsAction = button('Chats', openChats, MessagesSquare, true)
const choose = $('#choose-project')
export const settings = $('#settings')
let destinations: Destinations | undefined
let pins: Shortcut[] = []
let rows: Row[] = []
let current: Row | undefined
let refreshList: (() => void) | undefined

export function pinAction({ session, id }: Row) {
  const pinned = pins.some((p) => p.key === session)
  return button(
    pinned ? 'Unpin conversation' : 'Pin conversation',
    async () => {
      dialog.close()
      await change(pinned ? session : id, !pinned)
      toast(pinned ? 'Conversation unpinned' : 'Conversation pinned')
    },
    pinned ? PinOff : Pin,
    true,
  )
}

async function change(key: string, allow: boolean) {
  const data = await api('pin', { key, allow })
  setPins(data.pins)
}

export function setDestinations(options: Destinations) {
  destinations = options
}

export function setPins(items: Shortcut[]) {
  pins = items
  refreshList?.()
}

export function renderChats(items: Row[], selected?: Row) {
  updateUnread(rows, items, selected)
  rows = items
  const unread =
    rows.some(row => row.session !== selected?.session && isUnread(row.session, row.unread)) ||
    pins.some(pin => pin.key !== selected?.session && isUnread(pin.key, pin.unread))
  for (const target of [switchChat, chatsAction]) {
    target.classList.toggle('unread', unread)
    target.ariaDescription = unread ? 'Unread replies' : null
  }
  const route = newChatRoute()
  if (selected) {
    if (selected.session !== current?.session || selected.title !== current.title || selected.project !== current.project)
      thread.replaceChildren(...threadLabel(selected.session, selected))
  } else if (route) {
    thread.replaceChildren(...threadLabel(route.provider, { title: 'New chat', project: route.project }))
  } else thread.replaceChildren()
  choose.hidden = !!selected || !!route || !destinations
  current = selected
  thread.hidden = !selected && !route
  refreshList?.()
}

type Chat = Shortcut & { configuredProject: boolean }
type Directory = { items: Chat[]; incomplete: boolean }

function age(updated: number) {
  const minutes = Math.floor((Date.now() - updated) / 60000)
  if (minutes < 1) return 'now'
  if (minutes < 60) return minutes + 'm'
  if (minutes < 1440) return Math.floor(minutes / 60) + 'h'
  return Math.floor(minutes / 1440) + 'd'
}

function shortcut(item: Shortcut) {
  const open = threadButton(item.key, item, async () => {
    const list = open.closest('.chat-list')
    const chat = rows.find((r) => r.session === item.key) || (await api('chat', { key: item.key }))
    if (!dialog.open || !list?.isConnected) return
    dialog.close()
    selectChat(chat)
  })
  open.dataset.focusKey = 'chat:' + item.key
  if (item.key === current?.session) open.setAttribute('aria-current', 'true')
  const live = rows.find((row) => row.session === item.key)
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
    time.dateTime = new Date(item.updated).toISOString()
    time.title = new Date(item.updated).toLocaleString()
    meta.append(time)
  }
  open.append(meta)
  return open
}

icon(choose, 'Choose a project', Folder)
choose.append('Choose a project')
function chooseProject() {
  if (!destinations) return toast('Waiting for Agent to connect.')
  pickDestination(destinations)
}
choose.onclick = chooseProject
icon(switchChat, 'Chats and actions', LayoutGrid)
const start = button('New chat', chooseProject, Plus, true)
const attach = button('Attach', () => {
  menu.replaceChildren(back, attachmentBar())
  back.focus({ preventScroll: true })
}, Paperclip, true)
const back = button('Back to actions', () => {
  showActions()
  attach.focus({ preventScroll: true })
}, ArrowLeft)
function showActions() {
  menu.replaceChildren(chatsAction, start, call, attach, settings)
}
chatsAction.autofocus = true
menu.onbeforetoggle = event => {
  if (event.newState === 'open') showActions()
}
menu.onclick = event => {
  const target = event.target instanceof Element && event.target.closest('button')
  if (target && target !== attach && target !== back) menu.hidePopover()
}
function layoutMenu() {
  if (menu.matches(':popover-open')) menu.hidePopover()
  switchChat.popoverTargetElement = mobile.matches ? menu : null
  switchChat.ariaHasPopup = mobile.matches ? null : 'dialog'
  switchChat.onclick = mobile.matches ? null : openChats
}
layoutMenu()
mobile.addEventListener('change', layoutMenu)
switchChat.setAttribute('aria-keyshortcuts', 'Control+k Meta+k')
document.addEventListener('keydown', event => {
  if (!(event.metaKey || event.ctrlKey) || event.key.toLowerCase() !== 'k' || event.altKey || event.shiftKey) return
  if (dialog.open || !switchChat.getClientRects().length) return
  event.preventDefault()
  openChats()
})

function openChats() {
  switchChat.focus({ preventScroll: true })
  const list = el('div', 'chat-list')
  const search = el('input', 'search')
  search.type = 'search'
  search.autofocus = matchMedia('(pointer: fine)').matches
  search.placeholder = 'Search chats'
  search.setAttribute('aria-label', search.placeholder)
  const cutoff = Date.now() - 12 * 60 * 60 * 1000
  const expanded = new Set<string>()
  const limits = new Map<string, number>()
  let recent: Directory | undefined
  let all: Directory | undefined
  let requestedAll = false

  async function load(since: number) {
    const data: Directory = await api('directory', { since }).catch(() => ({ items: [], incomplete: true }))
    if (!dialog.open || (since && all)) return
    if (since) recent = data
    else all = data
    render()
  }
  function loadAll() {
    if (requestedAll) return
    requestedAll = true
    void load(0)
  }
  search.oninput = () => {
    limits.clear()
    if (search.value.trim()) loadAll()
    render()
    list.scrollTop = 0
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
    if (!destinations) return toast('Waiting for Agent to connect.')
    const scroll = list.scrollTop
    const trigger = document.activeElement
    pickDestination(destinations, () => {
      show()
      list.scrollTop = scroll
      if (trigger instanceof HTMLButtonElement && trigger.isConnected) trigger.focus()
      else if (newChat.isConnected) newChat.focus()
    }, project)
  }

  function folder(project: string, items: Chat[], searching: boolean) {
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
    if (project) header.append(button('New chat in ' + label, () => create(project), Plus))
    group.append(header)
    for (const chat of items.slice(0, limit)) group.append(shortcut(project ? { ...chat, project: '' } : chat))
    if ((open || searching) && items.length > limit) {
      group.append(button('Show more', () => {
        limits.set(project, limit + 30)
        render()
      }))
    }
    if (open && !searching && !items.length && all && !all.incomplete)
      group.append(el('p', '', 'No chats'))
    list.append(group)
  }

  function render() {
    const scroll = list.scrollTop
    const focused = list.querySelector<HTMLElement>(':focus')?.dataset.focusKey
    const query = search.value.trim().toLowerCase()
    const directory = all || recent
    const matches = (item: Shortcut) =>
      !query || (item.title + ' ' + projectLabel(item.project)).toLowerCase().includes(query)
    const chats = new Map((directory?.items || []).map(item => [item.key, item]))
    for (const row of rows) {
      const updated = Math.max(row.created, chats.get(row.session)?.updated || 0)
      chats.set(row.session, { ...row, key: row.session, updated })
    }
    list.replaceChildren()
    for (const pin of pins) {
      const chat = chats.get(pin.key) || pin
      chats.delete(pin.key)
      if (!matches(chat)) continue
      if (!list.childElementCount) list.append(el('h3', '', 'Pinned'))
      const row = el('div', 'pinned')
      row.append(shortcut(chat), button('Unpin conversation', () => change(pin.key, false), PinOff))
      list.append(row)
    }
    const groups = new Map<string, Chat[]>()
    const projects = new Set<string>()
    const sorted = [...chats.values()].sort((a, b) => b.updated - a.updated)
    for (const chat of sorted) {
      const project = chat.configuredProject || chat.project === '~' ? chat.project : ''
      if (project && chat.updated > cutoff) projects.add(project)
      if (!matches(chat)) continue
      if (!query && !expanded.has(project) && chat.updated <= cutoff && !isUnread(chat.key, chat.unread)) continue
      if (!groups.has(project)) groups.set(project, [])
      groups.get(project)!.push(chat)
    }
    for (const project of destinations?.projects || []) projects.add(project)
    for (const project of projects) {
      const items = groups.get(project)
      if (items || projectLabel(project).toLowerCase().includes(query)) folder(project, items || [], !!query)
    }
    if (!query || groups.has('')) folder('', groups.get('') || [], !!query)
    if (directory?.incomplete) list.append(el('p', '', 'Some chats are unavailable.'))
    else if (all && !list.childElementCount) list.append(el('p', '', 'No matching chats'))
    list.scrollTop = scroll
    if (focused) list.querySelector<HTMLElement>('[data-focus-key="' + CSS.escape(focused) + '"]')?.focus({ preventScroll: true })
  }

  const newChat = button('New chat', () => create(), Plus, true)
  newChat.className = 'new-chat'
  const attachments = attachmentBar()
  function layout() {
    if (!list.isConnected) return
    const title = $('.title')
    const focused = document.activeElement === search
    if (mobile.matches) {
      list.after(title)
      title.lastElementChild!.before(search)
      newChat.remove()
      attachments.remove()
    } else {
      if (title.contains(search)) list.before(title, search)
      title.lastElementChild!.before(newChat)
      list.after(attachments)
    }
    if (focused) search.focus({ preventScroll: true })
  }
  function show() {
    sheet('Chats', search, list)
    layout()
  }
  let previous = ''
  refreshList = () => {
    const activity = rows.map(r => [r.id, r.title, r.state, !!r.approval, isUnread(r.session, r.unread), hasDraft(r.session)])
    const signature = JSON.stringify([destinations?.projects, pins, current?.session, activity])
    if (signature !== previous) render()
    previous = signature
  }
  refreshList()
  show()
  mobile.addEventListener('change', layout)
  const timer = window.setInterval(() => {
    for (const time of list.querySelectorAll('time')) time.textContent = age(Date.parse(time.dateTime))
  }, 30000)
  function cleanup() {
    clearInterval(timer)
    mobile.removeEventListener('change', layout)
    refreshList = undefined
    dialog.onclose = null
  }
  dialog.onclose = cleanup
  void load(cutoff)
}
