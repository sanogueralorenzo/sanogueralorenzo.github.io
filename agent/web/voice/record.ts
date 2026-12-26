import { ArrowUp, X } from 'lucide'
import { clock } from './clock'
import { api } from '../connection'
import { button, el } from '../ui'
import { waveform } from './waveform'

export async function record(
  mode: 'dictate' | 'attach',
  bar: HTMLElement,
  controller: AbortController,
  onStop: () => void,
) {
  if (!window.MediaRecorder) throw Error('Recording is unavailable in this browser.')
  const type = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/ogg;codecs=opus'].find((t) =>
    MediaRecorder.isTypeSupported(t),
  )
  if (!type) throw Error('This browser cannot record a supported format.')
  const { signal } = controller
  const cancel = button('Cancel recording', () => controller.abort(), X)
  bar.replaceChildren(cancel, el('span', '', 'Starting microphone…'))
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
  let timer = 0
  let stopWaveform: (() => void) | undefined
  const parts: Blob[] = []
  let action: 'review' | 'send' | undefined
  try {
    if (signal.aborted) return
    const recorder = new MediaRecorder(stream, { mimeType: type })
    const meter = el('time')
    const wave = el('canvas')
    wave.setAttribute('aria-hidden', 'true')
    function stop(next?: 'review' | 'send') {
      if (recorder.state === 'inactive') return
      action = next
      recorder.stop()
      onStop()
    }
    signal.addEventListener('abort', () => stop(), { once: true })
    const review = button(mode === 'dictate' ? 'Review' : 'Attach', () => stop('review'))
    review.setAttribute('aria-label', mode === 'dictate' ? 'Review dictation' : 'Attach recording')
    review.className = 'review'
    bar.replaceChildren(cancel, wave, meter, review)
    if (mode === 'dictate') {
      const arrow = button('Send dictation', () => stop('send'), ArrowUp)
      arrow.className = 'primary'
      bar.append(arrow)
    }
    stopWaveform = waveform(stream, wave)
    timer = clock(meter, (seconds) => {
      if (seconds >= 120) stop('review')
    })
    await new Promise<void>((resolve, reject) => {
      recorder.ondataavailable = (e) => parts.push(e.data)
      recorder.onerror = () => reject(Error('Recording interrupted.'))
      recorder.onstop = () => resolve()
      recorder.start()
    })
  } finally {
    clearInterval(timer)
    stopWaveform?.()
    stream.getTracks().forEach((track) => track.stop())
  }
  if (!action || signal.aborted) return
  const mime = type.split(';')[0]
  if (mode === 'attach')
    return new File(parts, 'Recording.' + (mime === 'audio/mp4' ? 'm4a' : mime.slice(6)), { type: mime })
  bar.replaceChildren(el('span', '', 'Transcribing…'))
  const response = await api('dictate', new Blob(parts, { type: mime }))
  const text = response.text?.trim()
  if (!text) throw Error('No speech detected.')
  return { text, send: action === 'send' }
}
