import { api, watch, type Recent, type Destinations, type Row, type Shortcut, type Updates } from '../connection'
import { followChat, initComposer, newChatRoute, selectedSession, selectChat } from '../composer'
import { renderActivity } from '../composer/activity'
import { renderConversation } from '../conversation'
import { showReference } from '../conversation/messages'
import { $, dialog, toast } from '../ui'
import { openChats } from './directory'
import { navigation } from './navigation'
import { openModels } from './models'
import { markVisibleRead, updateUnread } from './unread'

export type Chats = Readonly<{
  rows: readonly Recent[]
  current?: Row
  pins: readonly Shortcut[]
  destinations?: Destinations
  computer?: string
}>
export type ChangePin = (key: string, allow: boolean) => Promise<void>

export function startChats(params: URLSearchParams, status: (value: string) => void) {
  let state: Chats = { rows: [], pins: [] }
  let loaded = false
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
      state = { ...state, current: updated }
      renderNavigation(previous)
    })
  }

  function locate() {
    if (!loaded || !attention || document.hidden) return
    const row = state.rows.find(r => r.id === attention)
    if (row && row.session !== state.current?.session && !newChatRoute() && !$('#compose').hidden) selectChat(row.session)
    else void showReference(attention).catch(toast)
    attention = null
  }
  navigator.serviceWorker?.addEventListener('message', event => {
    attention = event.data.message
    locate()
  })

  function selection() {
    return selectedSession() ?? (newChatRoute() ? '' : undefined)
  }

  function focus(force: boolean, row?: Row) {
    const previous = state.current
    const target = selectedSession()
    const retained = previous?.session === target ? previous : undefined
    const current = row ? { ...row, answer: row.answer ?? (retained?.id === row.id ? retained.answer : '') } : retained
    state = { ...state, current }
    markVisibleRead(current)
    renderNavigation(previous)
    refreshList?.()
    if (!force && current === previous) return
    renderActivity(current)
    followChat(current)
    $('#empty').hidden = !!current || !!target
    renderConversation(current, previous, force)
  }

  function render(data: Updates) {
    const rows = data.recent ?? state.rows
    if (data.recent) updateUnread(state.rows, rows)
    state = {
      rows,
      current: state.current,
      destinations: data.destinations ?? state.destinations,
      pins: data.pins ?? state.pins,
      computer: data.computer ?? state.computer,
    }
    const first = !loaded
    loaded = true
    focus(first, data.current)
    locate()
  }

  const subscribe = watch(selection(), render, status)
  void initComposer(params.get('share'), () => {
    const next = selection()
    if (!state.current || state.current.session !== next) subscribe(next)
    focus(true)
  }).catch(toast)
}
