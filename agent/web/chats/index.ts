import { api, type Destinations, type Row, type Shortcut, type Updates } from '../connection'
import { followChat, initComposer, newChatRoute, selectedSession, selectChat } from '../composer'
import { renderActivity } from '../composer/activity'
import { renderConversation } from '../conversation'
import { showReference } from '../conversation/messages'
import { $, dialog, toast } from '../ui'
import { activeCall } from '../voice'
import { openChats } from './directory'
import { navigation } from './navigation'
import { openModels } from './models'
import { markVisibleRead, updateUnread } from './unread'

export type Chats = Readonly<{
  rows: readonly Row[]
  current?: Row
  pins: readonly Shortcut[]
  destinations?: Destinations
  computer?: string
}>
export type ChangePin = (key: string, allow: boolean) => Promise<void>

function mergeRows(rows: readonly Row[], { items, recent }: Updates) {
  const updated = new Map(rows.map(row => [row.id, row]))
  for (const row of items) {
    const answer = row.answer ?? updated.get(row.id)?.answer ?? ''
    updated.set(row.id, { ...row, answer })
  }
  return recent.flatMap(id => updated.get(id) || [])
}

export function startChats(params: URLSearchParams) {
  let state: Chats = { rows: [], pins: [] }
  let loaded = false
  let restoring: string | undefined
  let attention = params.get('message')
  let refreshList: (() => void) | undefined
  const read = () => state
  const renderNavigation = navigation(read, showChats, showModels, changePin)
  dialog.addEventListener('close', () => markVisibleRead(state.current))

  async function changePin(key: string, allow: boolean) {
    const { pins } = await api('pin', { key, allow })
    state = { ...state, pins }
    renderNavigation(state.current)
    refreshList?.()
  }

  function showChats() {
    const refresh = openChats(read, changePin)
    refreshList = refresh
    dialog.addEventListener('close', () => {
      if (refreshList === refresh) refreshList = undefined
    }, { once: true })
  }

  function showModels() {
    const { current } = state
    if (!current) return
    openModels(current, settings => {
      const previous = state.current
      if (previous?.session !== current.session) return
      const updated = { ...previous, ...settings }
      state = { ...state, current: updated, rows: state.rows.map(r => r === previous ? updated : r) }
      renderNavigation(previous)
    })
  }

  function locate() {
    if (!loaded || !attention || document.hidden) return
    const row = state.rows.find(r => r.id === attention)
    if (row && row !== state.current && !newChatRoute() && !$('#compose').hidden) selectChat(row)
    else void showReference(attention).catch(toast)
    attention = null
  }
  navigator.serviceWorker?.addEventListener('message', event => {
    attention = event.data.message
    locate()
  })

  async function restore(key: string) {
    restoring = key
    try {
      const row: Row = await api('chat', { key })
      if (restoring === key && selectedSession() === key) focus(true, row)
    } catch (error) {
      if (restoring === key) toast(error)
    } finally {
      if (restoring === key) restoring = undefined
    }
  }

  function focus(force: boolean, extra?: Row) {
    const { current: previous, rows } = state
    const route = newChatRoute()
    const call = activeCall()
    const target = selectedSession() || call?.session
    const current = target
      ? rows.find(r => r.session === target) || extra || (previous?.session === target ? previous : undefined)
      : route || call ? undefined : rows[0]
    if (current || !target || call) restoring = undefined
    else if (loaded && restoring !== target) void restore(target)
    state = { ...state, current }
    markVisibleRead(current)
    renderNavigation(previous)
    refreshList?.()
    renderActivity(rows, current)
    if (!force && current === previous) return
    followChat(current)
    $('#empty').hidden = !!current || !!target
    renderConversation(current, previous, force)
  }

  function render(data: Updates) {
    const rows = mergeRows(state.rows, data)
    updateUnread(state.rows, rows)
    state = {
      rows,
      current: state.current,
      destinations: data.destinations ?? state.destinations,
      pins: data.pins ?? state.pins,
      computer: data.computer ?? state.computer,
    }
    const first = !loaded
    loaded = true
    focus(first)
    locate()
  }

  const ready = initComposer(params.get('share'), row => focus(true, row)).catch(toast)
  return { ready, render }
}
