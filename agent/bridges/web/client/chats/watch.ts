import { RefreshCw } from 'lucide'
import { events, post } from '../connection'
import type { Card, Destinations, Recent, Row, Shortcut } from './types'
import { $, button, confirmAction } from '../ui'
import { currentDraft, hasUnsentDrafts } from '../composer/drafts'
import type { Activity } from '../conversation/activity'
import { archiveTransitions } from '../conversation/archive'
import type { Progress } from '../conversation/progress'

export let pageSize: number

export type Updates = {
  pageSize?: number
  timeline?: {
    ids?: string[]
    displaced?: string[]
    rows: Card[]
  }
  current?: Omit<Row, 'answer'> & { answer?: string }
  progress?: Progress
  activity?: Activity
  recent?: Recent[]
  problem: string | null
  pins?: Shortcut[]
  active: boolean
  computer?: string
  destinations?: Destinations
}

function selection() {
  const { session, route } = currentDraft().message
  return { session: route ? '' : session }
}

function hasPendingChanges() {
  return hasUnsentDrafts() || !!document.querySelector('#queue-edit')
}

export function refreshPage() {
  if (!hasPendingChanges()) return location.reload()
  confirmAction('Refresh', 'Refreshing will discard unsent drafts and edits and interrupt any current action.', () => location.reload())
}

export function watch(update: (changes: Updates) => void, follow: (session: string) => void) {
  const banner = $('#status')
  const refresh = button('Update available', refreshPage, RefreshCw, true)
  refresh.ariaDescription = refresh.title = 'Refresh Agent Web'
  function status(value: string | HTMLButtonElement) {
    if ((banner.firstElementChild ?? banner.textContent) === value) return
    banner.replaceChildren(value)
    banner.hidden = !value
  }
  let connection: { controller: AbortController; session?: string } | undefined
  let tries = 0
  let retry = 0
  function sleep() {
    connection?.controller.abort()
    connection = undefined
    clearTimeout(retry)
  }
  const connect = () => subscribe(false)
  async function subscribe(select: boolean) {
    sleep()
    if (document.hidden || !navigator.onLine) return
    const target = selection()
    const active = new AbortController()
    connection = { controller: active, session: target.session }
    let timer = 0
    function heartbeat(running = !!timer) {
      clearTimeout(timer)
      timer = running ? window.setTimeout(() => active.abort(), 65000) : 0
    }
    try {
      heartbeat(true)
      const response = await post('watch', { ...target, select }, active.signal)
      if (active.signal.aborted) return
      const version = response.headers.get('x-agent-ui')
      const outdated = version && version !== document.documentElement.dataset.version
      if (outdated && !hasPendingChanges() && !document.querySelector(':modal')) {
        sleep()
        location.reload()
        return
      }
      for await (const data of events<Updates | { selection: string }>(response, heartbeat)) {
        if (active.signal.aborted) return
        if ('selection' in data) {
          if (data.selection !== selection().session) follow(data.selection)
          continue
        }
        const transitions = archiveTransitions(data.timeline?.ids)
        if (transitions) await transitions
        if (active.signal.aborted) return
        if (data.pageSize) pageSize = data.pageSize
        tries = 0
        if (data.active !== !!timer) heartbeat(data.active)
        status(data.problem || (outdated ? refresh : ''))
        update(data)
      }
    } catch (e) {
      if (!(e instanceof TypeError) && !active.signal.aborted) console.error(e)
    } finally {
      active.abort()
      clearTimeout(timer)
      if (connection?.controller === active) {
        connection = undefined
        status('Reconnecting…')
        retry = window.setTimeout(connect, Math.min(15000, 500 * 2 ** tries++))
      }
    }
  }
  window.addEventListener('online', connect)
  window.addEventListener('offline', sleep)
  window.addEventListener('pagehide', sleep)
  window.addEventListener('pageshow', (e) => {
    if (e.persisted) connect()
  })
  document.addEventListener('visibilitychange', connect)
  void connect()
  return (select = false) => {
    const { session } = selection()
    if (session !== undefined && connection?.session === session) return
    tries = 0
    void subscribe(select)
  }
}
