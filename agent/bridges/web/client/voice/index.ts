import { currentDraft } from '../composer/drafts'
import { $ } from '../ui'
import { suspendActivity } from '../conversation/activity'
import { call, type CallTarget } from './call'
import { record, type Recording } from './record'

type Capture = ({ mode: 'call' } & CallTarget) | Recording
export type Mode = Capture['mode']
let active: { mode: Mode; controller: AbortController } | undefined

export function endCall() {
  if (active?.mode === 'call') active.controller.abort()
}

export async function capture(target: Capture, onActiveChange?: (active: boolean) => void) {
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
  suspendActivity(signal)
  if (mode !== 'dictate') {
    compose.hidden = true
    bar.hidden = false
  }
  signal.onabort = () => {
    active = undefined
    bar.hidden = true
    bar.replaceChildren()
    compose.hidden = false
    onActiveChange?.(false)
  }
  let capturing = true
  function hide() {
    if (capturing) controller.abort()
  }
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && !document.querySelector(':modal, :popover-open')) controller.abort()
  }, { signal })
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && mode !== 'call' && !currentDraft().picking) hide()
  }, { signal })
  window.addEventListener('pagehide', hide, { signal })
  try {
    onActiveChange?.(true)
    if (mode === 'call') return await call(target, bar, controller)
    return await record(target, bar, controller, () => {
      capturing = false
    })
  } catch (error) {
    if (!signal.aborted) throw error
  } finally {
    controller.abort()
  }
}
