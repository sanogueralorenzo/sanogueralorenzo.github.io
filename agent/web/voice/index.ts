import { $, el } from '../ui'
import { call, type CallTarget } from './call'
import { record } from './record'

type Capture = ({ mode: 'call' } & CallTarget) | { mode: 'dictate' | 'attach'; destination?: string }
export type Mode = Capture['mode']
let active: { mode: Mode; controller: AbortController } | undefined

export function endCall() {
  if (active?.mode === 'call') active.controller.abort()
}

export async function capture(target: Capture) {
  const { mode } = target
  if (active) return
  if (!navigator.mediaDevices?.getUserMedia)
    throw Error('Voice requires HTTPS and microphone access.')
  if (mode === 'call' && target.session && !target.session.startsWith('codex:') && !target.session.startsWith('codex-'))
    throw Error('Select a Codex chat for live voice.')
  const controller = new AbortController()
  const { signal } = controller
  active = { mode, controller }
  const bar = $('#record')
  const compose = $('#compose')
  const label = mode !== 'call' && target.destination ? el('div', 'dictation-target', target.destination) : null
  if (label) bar.before(label)
  compose.hidden = true
  bar.hidden = false
  signal.onabort = () => {
    active = undefined
    label?.remove()
    bar.hidden = true
    bar.replaceChildren()
    compose.hidden = false
  }
  let capturing = true
  function hide() {
    if (capturing) controller.abort()
  }
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && !document.querySelector(':modal')) hide()
  }, { signal })
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && mode !== 'call') hide()
  }, { signal })
  window.addEventListener('pagehide', hide, { signal })
  try {
    if (mode === 'call') return await call(target, bar, controller)
    return await record(mode, bar, controller, () => {
      capturing = false
    })
  } catch (error) {
    if (!signal.aborted) throw error
  } finally {
    controller.abort()
  }
}
