import { ChevronRight, createElement, FileText, Pin, PinOff } from 'lucide'
import { api, type Row, type Shortcut } from './connection'
import { selectChat } from './composer'
import { $, button, dialog, el, icon, sheet, threadButton, threadLabel, toast } from './ui'

const thread = $('#thread')
const switchChat = $('#switch-chat')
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

export function setPins(items: Shortcut[]) {
  pins = items
  refreshList?.()
}

export function renderChats(items: Row[], selected?: Row) {
  rows = items
  if (
    selected &&
    (selected.session !== current?.session ||
      selected.title !== current.title ||
      selected.project !== current.project)
  ) {
    thread.replaceChildren(...threadLabel(selected.session, selected))
  }
  current = selected
  thread.hidden = !selected
}

type Chat = Shortcut & { configuredProject: boolean; updated: number }
type Directory = { items: Chat[]; incomplete: boolean }
const filters = ['All', 'Recent', 'Other'] as const
type Filter = (typeof filters)[number]

function shortcut(item: Shortcut) {
  const open = threadButton(item.key, item, async () => {
    const list = open.closest('.chat-list')
    const chat = rows.find((r) => r.session === item.key) || (await api('chat', { key: item.key }))
    if (!dialog.open || !list?.isConnected) return
    dialog.close()
    selectChat(chat)
  })
  if (item.key === current?.session) open.setAttribute('aria-current', 'true')
  return open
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
switchChat.onclick = () => {
  const list = el('div', 'chat-list')
  const bar = el('div', 'chat-filters')
  const cutoff = Date.now() - 12 * 60 * 60 * 1000
  let filter: Filter = 'Recent'
  let recent: Directory | undefined
  let all: Directory | undefined
  let requestedAll = false

  function render() {
    const data = filter === 'Recent' ? recent : all
    const expanded = new Map(
      [...list.querySelectorAll('details')].map((d) => [d.firstChild?.textContent, d.open]),
    )
    list.replaceChildren()
    if (filter !== 'Other' && pins.length) {
      list.append(el('h3', '', 'Pinned'))
      for (const item of pins) {
        const row = el('div', 'pinned')
        row.append(
          shortcut(item),
          button('Unpin conversation', () => change(item.key, false), PinOff),
        )
        list.append(row)
      }
    }

    const groups = new Map<string, Chat[]>()
    const other: Chat[] = []
    const pinned = new Set(pins.map((p) => p.key))
    const chats = new Map((data?.items || []).map((item) => [item.key, item]))
    for (const row of rows) {
      if (!chats.has(row.session)) chats.set(row.session, { ...row, key: row.session, updated: row.created })
    }
    for (const chat of [...chats.values()].sort((a, b) => b.updated - a.updated)) {
      if (pinned.has(chat.key) || (filter === 'Recent' && chat.updated <= cutoff)) continue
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
  render()
  sheet('Chats', list, bar)
  refreshList = render
  dialog.onclose = () => {
    list.remove()
    bar.remove()
    refreshList = undefined
    dialog.onclose = null
  }
  void load(cutoff)
}
