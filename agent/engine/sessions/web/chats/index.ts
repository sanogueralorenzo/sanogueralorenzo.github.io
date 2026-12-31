import { History } from 'lucide'
import { historyDialog, openHistory, renderHistory } from '../conversation/history'
import { currentDraft, hasDraft, selectedSession } from '../composer/drafts'
import { timeline } from '../conversation/timeline'
import { destinationBar } from './suggestions'
import { api } from '../connection'
import type { Chats, Row } from './types'
import { withProgress } from '../conversation/progress'
import { allChats, followChat, initComposer, replyTo } from '../composer'
import { renderActivity } from '../conversation/activity'
import { renderSending } from '../conversation'
import { showReference } from '../conversation/prompt'
import { $, dialog, icon, toast } from '../ui'
import { watch, type Updates } from './watch'
import { openChats } from './directory'
import { bindSessionLinks } from './links'
import { navigation } from './navigation'
import { openSettings, renderDefaults } from './settings'
import { openModels } from './models'
import { updateUnread } from './unread'

function updatedRow({ current, progress }: Partial<Updates>, previous?: Row): Row | undefined {
  if (progress && previous?.id === progress.id) return withProgress(previous, progress)
  if (!current) return previous
  return { ...current, answer: current.answer ?? (previous?.id === current.id ? previous.answer : '') }
}

export function startChats(params: URLSearchParams) {
  let state: Chats = { rows: [], pins: [] }
  let requested = params.get('session')
  window.addEventListener('agent-session', event => {
    requested = (event as CustomEvent<string>).detail
    locate()
  })
  let attention = params.get('message')
  let refreshList: (() => void) | undefined
  const read = () => state
  const history = $('#open-history')
  icon(history, 'Chat history', History)
  const showHistory = () => {
    if (state.current) openHistory(state.current)
  }
  history.onclick = showHistory
  const feed = timeline(showHistory)
  historyDialog.addEventListener('close', feed.read)
  bindSessionLinks(read, feed.thread)
  const bar = destinationBar(read, feed.thread)
  const renderNavigation = navigation(read, showChats, showSettings)

  function draftChanged() {
    renderSending()
    bar.suggest()
  }

  async function changePin(key: string, allow: boolean) {
    const { pins } = await api('pin', { key, allow })
    state = { ...state, pins }
    renderNavigation()
    refreshList?.()
  }

  function showChats() {
    refreshList = openChats(read, changePin)
    dialog.addEventListener('beforetoggle', () => { refreshList = undefined }, { once: true })
  }

  function showSettings() {
    openSettings(read, changePin, showModels)
  }

  function showModels() {
    const { current } = state
    if (!current) return
    openModels(current, showSettings, settings => {
      const previous = state.current
      if (previous?.session !== current.session) return
      state = { ...state, current: { ...previous, ...settings } }
    })
  }

  function locate() {
    if (!state.destinations || document.hidden) return
    if (requested) {
      const session = requested
      requested = null
      dialog.close()
      historyDialog.close()
      replyTo(session, { focus: false })
    }
    if (!attention) return
    const id = attention
    attention = null
    const row = state.rows.find(r => r.id === id)
    const { busy } = currentDraft()
    if (row && row.session !== state.current?.session && !busy && !$('#compose').hidden && !historyDialog.open) replyTo(row.session, { focus: false })
    else void showReference(id).catch(toast)
  }
  navigator.serviceWorker?.addEventListener('message', event => {
    requested = event.data.session
    attention = requested ? null : event.data.message
    locate()
  })

  function render(data: Partial<Updates> = {}, force = !state.destinations) {
    const previous = state.current
    const target = selectedSession()
    const removed = previous && target === previous.session && data.timeline?.ids && !data.current &&
      !data.timeline.ids.includes(previous.id)
    if (removed) {
      historyDialog.close()
      if (!hasDraft(previous.session)) {
        const last = feed.render(data, undefined, previous, false)
        if (!last || !replyTo(last, { focus: false, select: false })) allChats()
        return
      }
      toast('Chat archived on another device. Select a chat for your draft.')
    }
    const retained = !removed && previous?.session === target ? previous : undefined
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
    if (changed || directoryChanged) renderNavigation()
    if (data.destinations) renderDefaults(data.destinations)
    if (directoryChanged) refreshList?.()
    if (changed || data.destinations) {
      history.hidden = !current
      followChat(current, removed ? undefined : feed.thread(target), state.destinations?.provider)
      bar.render()
    }
    feed.render(data, current, previous, force)
    if (changed || data.timeline) bar.trackSelection()
    if (historyDialog.open && (data.current || data.progress)) renderHistory(current, previous, !!data.progress)
    if (data.activity || !current) renderActivity(current, data.activity)
    locate()
  }

  document.addEventListener('visibilitychange', () => {
    if (!document.hidden || dialog.open || $('#compose').hidden) return
    historyDialog.close()
    renderActivity()
    feed.clear()
    state = { rows: [], pins: [] }
    $('#transcript').replaceChildren()
  })

  const subscribe = watch(render, session => {
    if (document.hidden || requested || attention || currentDraft().busy || $('#compose').hidden ||
        document.querySelector(':modal, :popover-open, #queue-edit, .hangup')) return
    replyTo(session, { focus: false, select: false })
  })
  void initComposer(params.get('share'), select => {
    $('#transcript').replaceChildren()
    if (!state.current || state.current.session !== selectedSession()) subscribe(select)
    render({}, true)
  }, draftChanged).catch(toast)
}
