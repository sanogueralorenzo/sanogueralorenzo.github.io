import { ChevronRight, CircleAlert, Clock3, createElement, FileText, Pencil, Pin, PinOff, Plus } from 'lucide'
import { api, type Destinations, type Row, type Shortcut } from './connection'
import { newChatRoute, selectChat } from './composer'
import { hasDraft } from './drafts'
import { pickDestination } from './newChat'
import { $, button, dialog, el, icon, sheet, threadButton, threadLabel, toast } from './ui'

const thread = $('#thread')
const switchChat = $('#switch-chat')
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
  rows = items
  const route = newChatRoute()
  if (selected) {
    if (selected.session !== current?.session || selected.title !== current.title || selected.project !== current.project)
      thread.replaceChildren(...threadLabel(selected.session, selected))
  } else if (route) {
    thread.replaceChildren(...threadLabel(route.provider, { title: 'New chat', project: route.project }))
  } else thread.textContent = 'Chats'
  current = selected
  thread.hidden = !selected && !route
  refreshList?.()
}

type Chat = Shortcut & { configuredProject: boolean }
type Directory = { items: Chat[]; incomplete: boolean }
const filters = ['All', 'Recent', 'Other'] as const
type Filter = (typeof filters)[number]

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
  if (item.key === current?.session) open.setAttribute('aria-current', 'true')
  const live = rows.find((row) => row.session === item.key)
  const meta = el('small', 'chat-meta')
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

function entry(item: Shortcut, pinned: boolean) {
  if (!pinned) return shortcut(item)
  const row = el('div', 'pinned')
  row.append(shortcut(item), button('Unpin conversation', () => change(item.key, false), PinOff))
  return row
}

function folder(name: string, chats: Chat[], expanded: boolean) {
  const group = el('details')
  const header = el('summary')
  header.append(el('span', '', name), createElement(ChevronRight))
  group.append(header)
  function populate() {
    for (const chat of chats) group.append(shortcut({ ...chat, project: '' }))
  }
  group.open = expanded
  if (expanded) populate()
  else group.addEventListener('toggle', populate, { once: true })
  return group
}

icon(switchChat, 'Chats', FileText)
switchChat.onclick = openChats
thread.onclick = openChats

function openChats() {
  const list = el('div', 'chat-list')
  const bar = el('div', 'chat-filters')
  const cutoff = Date.now() - 12 * 60 * 60 * 1000
  let filter: Filter = 'Recent'
  let recent: Directory | undefined
  let all: Directory | undefined
  let requestedAll = false

  function render() {
    const data = filter === 'Recent' ? recent : all
    const scroll = list.scrollTop
    const expanded = new Map(
      [...list.querySelectorAll('details')].map((d) => [d.firstChild?.textContent, d.open]),
    )
    list.replaceChildren()
    const groups = new Map<string, Chat[]>()
    const other: Chat[] = []
    const pinned = new Set(pins.map((p) => p.key))
    const chats = new Map((data?.items || []).map((item) => [item.key, item]))
    for (const row of rows) {
      const updated = Math.max(row.created, chats.get(row.session)?.updated || 0)
      chats.set(row.session, { ...row, key: row.session, updated })
    }
    const sorted = [...chats.values()].sort((a, b) => b.updated - a.updated)
    const latest = filter === 'Recent' ? sorted.slice(0, 3) : []
    if (latest.length) {
      list.append(el('h3', '', 'Latest'))
      for (const chat of latest) list.append(entry(chat, pinned.has(chat.key)))
    }
    const remaining = pins.filter(p => !latest.some(chat => chat.key === p.key))
    if (filter !== 'Other' && remaining.length) {
      list.append(el('h3', '', 'Pinned'))
      for (const pin of remaining) list.append(entry(chats.get(pin.key) || pin, true))
    }
    for (const chat of sorted) {
      if (pinned.has(chat.key) || latest.includes(chat) || (filter === 'Recent' && chat.updated <= cutoff)) continue
      if (!chat.configuredProject) other.push(chat)
      else if (filter !== 'Other') {
        if (!groups.has(chat.project)) groups.set(chat.project, [])
        groups.get(chat.project)!.push(chat)
      }
    }
    for (const [name, items] of groups) {
      list.append(folder(name, items, expanded.get(name) ?? filter === 'Recent'))
    }
    if (other.length && filter !== 'Other') list.append(el('h3', '', 'Other'))
    for (const item of other) list.append(shortcut(item))
    if (!data) list.append(el('p', '', 'Loading chats…'))
    else if (data.incomplete) list.append(el('p', '', 'Some chats are unavailable.'))
    else if (!list.childElementCount) {
      const empty = { All: 'No chats', Recent: 'No chats in the last 12 hours', Other: 'No other chats' }
      list.append(el('p', '', empty[filter]))
    }
    list.scrollTop = scroll
  }

  async function load(since: number) {
    const data: Directory = await api('directory', { since }).catch(() => ({ items: [], incomplete: true }))
    if (!dialog.open || !list.isConnected) return
    if (since) {
      recent = data
      if (filter === 'Recent') render()
    } else {
      all = data
      if (filter !== 'Recent') render()
    }
  }

  for (const name of filters) {
    const tab = button(name, () => {
      if (name === filter) return
      filter = name
      for (const b of bar.children) b.ariaPressed = String(b === tab)
      list.replaceChildren()
      render()
      list.scrollTop = 0
      if (name !== 'Recent' && !requestedAll) {
        requestedAll = true
        void load(0)
      }
    })
    tab.ariaPressed = String(name === filter)
    bar.append(tab)
  }
  const start = button('New conversation', () => {
    if (!destinations) return toast('Waiting for Agent to connect.')
    cleanup()
    pickDestination(destinations, openChats)
  }, Plus, true)
  start.className = 'new-chat'
  let previous = ''
  refreshList = () => {
    const activity = rows.map(r => [r.id, r.title, r.state, !!r.approval, hasDraft(r.session)])
    const signature = JSON.stringify([pins, current?.session, activity])
    if (signature !== previous) render()
    previous = signature
  }
  refreshList()
  sheet('Chats', start, list, bar)
  const timer = window.setInterval(() => {
    for (const time of list.querySelectorAll('time')) time.textContent = age(Date.parse(time.dateTime))
  }, 30000)
  function cleanup() {
    clearInterval(timer)
    refreshList = undefined
    dialog.onclose = null
  }
  dialog.onclose = cleanup
  void load(cutoff)
}
