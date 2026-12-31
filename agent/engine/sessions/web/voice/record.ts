import { rememberTranscript } from './history'
import { ArrowUp, AudioLines, Sparkles, X, createElement } from 'lucide'
import { clock, record as capture, waveform } from '../../../../../voice/web'
import { api } from '../connection'
import { button, el } from '../ui'

export type Recording = { mode: 'dictate' | 'attach'; destination?: string }

function status(text: string) {
  const state = el('div', 'record-status', text)
  state.setAttribute('role', 'status')
  state.prepend(createElement(AudioLines))
  return state
}

export async function record(
  { mode, destination }: Recording,
  bar: HTMLElement,
  controller: AbortController,
  onStop: () => void,
) {
  const { signal } = controller
  const cancel = button('Cancel recording', () => controller.abort(), X)
  bar.replaceChildren(cancel, status('Starting mic'))
  let action: 'shorten' | 'dictate' = 'dictate'
  let send = false
  let timer: number | undefined
  let stopWaveform: (() => void) | undefined
  const audio = await capture(signal, (stream, stop) => {
    const meter = el('time')
    const wave = el('canvas')
    wave.setAttribute('aria-hidden', 'true')
    const finish = mode === 'dictate'
      ? button('Send dictation', () => { send = true; stop() }, ArrowUp)
      : button('Attach', stop)
    finish.className = mode === 'dictate' ? 'primary' : 'attach'
    if (destination) {
      finish.title = 'Send dictation to ' + destination
      finish.ariaDescription = destination
    }
    bar.replaceChildren(cancel, wave, meter)
    if (mode === 'dictate') {
      bar.append(button('Shorten and review', () => { action = 'shorten'; stop() }, Sparkles))
    }
    bar.append(finish)
    stopWaveform = waveform(stream, wave)
    timer = clock(meter, stop)
  }).finally(() => {
    clearInterval(timer)
    stopWaveform?.()
    onStop()
  })
  if (!audio || signal.aborted) return
  const mime = audio.type
  if (mode === 'attach') {
    const extension = mime === 'audio/mp4' ? 'm4a' : mime === 'audio/webm' ? 'weba' : 'ogg'
    return new File([audio], 'Recording.' + extension, { type: mime })
  }
  cancel.ariaLabel = cancel.title = 'Cancel transcription'
  bar.replaceChildren(cancel, status(action === 'dictate' ? 'Transcribing' : 'Transcribing and shortening'))
  const response = await api(action, audio, signal)
  if (signal.aborted) return
  const text = response.text?.trim()
  if (!text) throw Error('No speech detected.')
  rememberTranscript(text)
  return { text, send }
}
