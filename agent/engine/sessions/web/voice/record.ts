import { ArrowUp, MessageCircleMore, X, createElement } from 'lucide'
import { clock, record as capture, waveform } from '../../../../../voice/web'
import { api } from '../connection'
import { button, el } from '../ui'

export type Recording = { mode: 'attach' } | {
  mode: 'dictate'
  destination?: string
  onTranscript: (text: string, send: boolean) => Promise<void>
}

export async function record(
  target: Recording,
  bar: HTMLElement,
  controller: AbortController,
  onStop: () => void,
) {
  const { signal } = controller
  const cancel = button('Cancel recording', () => controller.abort(), X)
  const status = el('div', 'record-status', 'Starting mic')
  status.setAttribute('role', 'status')
  bar.replaceChildren(cancel, status)
  let send = false
  let timer: number | undefined
  let stopWaveform: (() => void) | undefined
  const audio = await capture(signal, (stream, stop) => {
    const meter = el('time')
    const wave = el('div', 'voice-bars')
    wave.setAttribute('aria-hidden', 'true')
    const finish = target.mode === 'dictate'
      ? button('Send dictation', () => { send = true; stop() }, ArrowUp)
      : button('Attach', stop)
    finish.className = target.mode === 'dictate' ? 'primary' : 'attach'
    if (target.mode === 'dictate' && target.destination) {
      finish.title = 'Send dictation to ' + target.destination
      finish.ariaDescription = target.destination
    }
    status.replaceChildren(wave, meter)
    status.ariaLabel = 'Recording'
    bar.append(finish)
    stopWaveform = waveform(stream, wave)
    timer = clock(meter, stop)
  }).finally(() => {
    clearInterval(timer)
    stopWaveform?.()
    onStop()
  })
  if (!audio || signal.aborted) return
  if (target.mode === 'attach') {
    const mime = audio.type
    const extension = mime === 'audio/mp4' ? 'm4a' : mime === 'audio/webm' ? 'weba' : 'ogg'
    return new File([audio], 'Recording.' + extension, { type: mime })
  }
  cancel.ariaLabel = cancel.title = 'Cancel transcription'
  bar.replaceChildren(cancel, status)
  status.ariaLabel = send ? 'Sending dictation' : 'Preparing draft'
  status.replaceChildren(send ? createElement(MessageCircleMore) : 'Preparing draft…')
  const response = await api('dictate', audio, signal)
  if (signal.aborted) return
  const text = response.text?.trim()
  if (!text) throw Error('No speech detected.')
  cancel.remove()
  await target.onTranscript(text, send)
}
