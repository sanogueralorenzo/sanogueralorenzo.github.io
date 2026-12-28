import { inTimeline, locked } from '../composer/drafts'
import { timeline } from '../conversation/timeline'
import { destination } from './destination'
import { suggestions } from './suggestions'
import { api } from '../connection'
import type { Destinations, Recent, Row, Shortcut } from './types'
import { followChat, initComposer, newChatRoute, selectedSession, selectChat } from '../composer'
import { renderActivity } from '../composer/activity'
import { renderConversation, renderProgress } from '../conversation'
import { showReference } from '../conversation/messages'
import { $, dialog, toast } from '../ui'
import { watch, type Updates } from './watch'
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

function updatedRow({ current, progress }: Partial<Updates>, previous?: Row): Row | undefined {
  if (progress && previous) return { ...previous, progress: progress.text, progressCount: progress.count }
  if (!current) return previous
  return { ...current, answer: current.answer ?? (previous?.id === current.id ? previous.answer : '') }
}

export function startChats(params: URLSearchParams) {
  let state: Chats = { rows: [], pins: [] }
  let attention = params.get('message')
  let refreshList: (() => void) | undefined
  const read = () => state
  const renderNavigation = navigation(read, showChats, showModels, changePin)
  const feed = timeline()
  const display = destination(showChats)
  const showDestination = () => display(state.current, feed.thread(selectedSession()))
  const suggest = suggestions(read)
  let all = inTimeline()
  dialog.addEventListener('close', () => {
    if (!all) markVisibleRead(state.current)
  })

  function draftChanged() {
    showDestination()
    void suggest()
    if (!locked()) feed.schedule()
  }

  async function changePin(key: string, allow: boolean) {
    const { pins } = await api('pin', { key, allow })
    state = { ...state, pins }
    renderNavigation(state.current)
    refreshList?.()
  }

  function showChats(search = false) {
    refreshList = openChats(read, changePin, search)
    dialog.addEventListener('beforetoggle', () => { refreshList = undefined }, { once: true })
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
    if (!state.destinations || !attention || document.hidden) return
    const row = state.rows.find(r => r.id === attention)
    if (row && row.session !== state.current?.session && !newChatRoute() && !$('#compose').hidden) selectChat(row.session)
    else void showReference(attention).catch(toast)
    attention = null
  }
  navigator.serviceWorker?.addEventListener('message', event => {
    attention = event.data.message
    locate()
  })

  function render(data: Partial<Updates> = {}, force = !state.destinations) {
    const previous = state.current
    const target = selectedSession()
    const retained = previous?.session === target ? previous : undefined
    const current = updatedRow(data, retained)
    if (data.recent) updateUnread(state.rows, data.recent)
    state = {
      current,
      rows: data.recent ?? state.rows,
      destinations: data.destinations ?? state.destinations,
      pins: data.pins ?? state.pins,
      computer: data.computer ?? state.computer,
    }
    if (data.activity || !current) renderActivity(current, data.activity)
    const changed = force || !!data.current || current?.session !== previous?.session
    const directoryChanged = data.recent || data.pins || data.destinations ||
      current?.session !== previous?.session || current?.title !== previous?.title
    if (changed && !all) markVisibleRead(current)
    if (changed || directoryChanged) renderNavigation(previous)
    if (directoryChanged) refreshList?.()
    if (changed) {
      followChat(current)
      showDestination()
      void suggest()
    }
    if (all) feed.render(data, current)
    else if (changed) {
      $('#empty').hidden = !!current || !!target
      renderConversation(current, previous, force)
    } else if (data.progress && current && retained) renderProgress(current, retained)
    locate()
  }

  const subscribe = watch(render)
  void initComposer(params.get('share'), () => {
    const switched = all !== inTimeline()
    all = inTimeline()
    if (switched) {
      feed.clear()
      renderConversation(undefined, state.current, true)
      state = { ...state, current: undefined }
    }
    if (switched || !state.current || state.current.session !== selectedSession()) subscribe()
    render({}, true)
  }, draftChanged).catch(toast)
}
