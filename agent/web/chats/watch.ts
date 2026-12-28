import { historySession } from '../conversation/history'
import { events, post } from '../connection'
import type { Destinations, Recent, Row, Shortcut } from './types'
import { $ } from '../ui'
import { newChatRoute, selectedSession } from '../composer'
import type { Activity } from '../conversation/activity'
import type { Progress } from '../conversation/progress'

export type Updates = {
  timeline?: {
    ids?: string[]
    rows: Row[]
    progress: Progress[]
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
  const reading = historySession()
  const session = reading ?? selectedSession() ?? (newChatRoute() ? '' : undefined)
  return { session, timeline: !reading && session !== '' }
}

export function watch(update: (changes: Updates) => void) {
  const banner = $('#status')
  function status(value: string) {
    if (banner.textContent === value) return
    banner.textContent = value
    banner.hidden = !value
  }
  let controller: AbortController | undefined
  let target = selection()
  let tries = 0
  let retry = 0
  function sleep() {
    controller?.abort()
    controller = undefined
    clearTimeout(retry)
  }
  async function connect() {
    sleep()
    if (document.hidden || !navigator.onLine) return
    target = selection()
    const reading = historySession()
    const active = new AbortController()
    controller = active
    let timer = 0
    function heartbeat() {
      clearTimeout(timer)
      timer = window.setTimeout(() => active.abort(), 65000)
    }
    try {
      heartbeat()
      const response = await post('watch', target, active.signal)
      if (active.signal.aborted) return
      const version = response.headers.get('x-agent-ui')
      if (version && version !== document.documentElement.dataset.version) {
        sleep()
        location.reload()
        return
      }
      for await (const data of events<Updates>(response, heartbeat)) {
        if (active.signal.aborted) return
        if (reading !== historySession()) continue
        tries = 0
        if (!data.active) clearTimeout(timer)
        status(data.problem || '')
        update(data)
      }
    } catch (e) {
      if (!(e instanceof TypeError) && !active.signal.aborted) console.error(e)
    } finally {
      active.abort()
      clearTimeout(timer)
      if (controller === active) {
        status('Reconnecting… Your draft is saved on this device.')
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
  return () => {
    const next = selection()
    if (controller && target.timeline === next.timeline && target.session === next.session) return
    tries = 0
    void connect()
  }
}
