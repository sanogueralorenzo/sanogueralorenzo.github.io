import { historyDialog, openHistory, renderHistory } from '../conversation/history'
import { inTimeline, locked } from '../composer/drafts'
import { timeline } from '../conversation/timeline'
import { destination } from './destination'
import { suggestions } from './suggestions'
import { api } from '../connection'
import type { Chats, Row } from './types'
import { withProgress } from '../conversation/progress'
import { followChat, initComposer, newChatRoute, selectedSession } from '../composer'
import { renderActivity } from '../conversation/activity'
import { renderSending, showConversation } from '../conversation'
import { showReference } from '../conversation/prompt'
import { $, dialog, toast } from '../ui'
import { watch, type Updates } from './watch'
import { openChats } from './directory'
import { navigation } from './navigation'
import { openModels } from './models'
import { updateUnread } from './unread'

function updatedRow({ current, progress }: Partial<Updates>, previous?: Row): Row | undefined {
  if (progress && previous?.id === progress.id) return withProgress(previous, progress)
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

  function draftChanged() {
    renderSending()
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
    if (row && row.session !== state.current?.session && !newChatRoute() && !$('#compose').hidden) openHistory(row.session)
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
    const changed = force || !!data.current || current?.session !== previous?.session
    const directoryChanged = data.recent || data.pins || data.destinations ||
      current?.session !== previous?.session || current?.title !== previous?.title
    if (changed || directoryChanged) renderNavigation(previous)
    if (directoryChanged) refreshList?.()
    if (changed) {
      followChat(current)
      showDestination()
      void suggest()
    }
    if (all) feed.render(data, current, force)
    else showConversation()
    if (data.activity || !current) renderActivity(current, data.activity)
    locate()
  }

  let reading: Row | undefined
  const subscribe = watch(data => {
    if (!historyDialog.open) return render(data)
    if (!data.current && !data.progress && !data.destinations) return
    const previous = reading
    reading = updatedRow(data, previous)
    renderHistory(reading, previous, !!data.progress)
  })
  historyDialog.ontoggle = () => {
    reading = undefined
    subscribe()
    if (!historyDialog.open) feed.schedule()
  }
  void initComposer(params.get('share'), () => {
    const switched = all !== inTimeline()
    all = inTimeline()
    if (switched) {
      feed.clear()
      $('#transcript').replaceChildren()
      $('#jump').hidden = true
      state = { ...state, current: undefined }
    }
    if (switched || !state.current || state.current.session !== selectedSession()) subscribe()
    render({}, true)
  }, draftChanged).catch(toast)
}
