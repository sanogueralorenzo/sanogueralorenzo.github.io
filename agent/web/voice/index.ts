import { $, dialog } from '../ui'
import { call } from './call'
import { record } from './record'

export type Mode = 'call' | 'dictate' | 'attach'
let active: { mode: Mode; controller: AbortController; session?: string } | undefined

export function activeCall() {
  return active?.mode === 'call' ? active : undefined
}

export function endCall() {
  activeCall()?.controller.abort()
}

export async function capture(mode: Mode, key?: string) {
  if (active) return
  if (!navigator.mediaDevices?.getUserMedia)
    throw Error('Voice requires HTTPS and microphone access.')
  if (mode === 'call' && key && !key.startsWith('codex:') && !key.startsWith('codex-'))
    throw Error('Select a Codex chat for live voice.')
  const controller = new AbortController()
  const { signal } = controller
  active = { mode, controller, session: key }
  const bar = $('#record')
  const compose = $('#compose')
  compose.hidden = true
  bar.hidden = false
  signal.onabort = () => {
    active = undefined
    bar.hidden = true
    bar.replaceChildren()
    compose.hidden = false
  }
  let capturing = true
  function hide() {
    if (capturing) controller.abort()
  }
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && !dialog.open) hide()
  }, { signal })
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && mode !== 'call') hide()
  }, { signal })
  window.addEventListener('pagehide', hide, { signal })
  try {
    if (mode === 'call') return await call(active, bar)
    return await record(mode, bar, controller, () => {
      capturing = false
    })
  } catch (error) {
    if (!signal.aborted) throw error
  } finally {
    controller.abort()
  }
}
