import { ArrowUp, AudioLines, X, createElement } from 'lucide'
import { clock } from './clock'
import { api } from '../connection'
import { button, el, motion } from '../ui'
import { waveform } from './waveform'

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
  if (!window.MediaRecorder) throw Error('Recording is unavailable in this browser.')
  const type = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/ogg;codecs=opus'].find((t) =>
    MediaRecorder.isTypeSupported(t),
  )
  if (!type) throw Error('This browser cannot record a supported format.')
  const { signal } = controller
  const cancel = button('Cancel recording', () => controller.abort(), X)
  bar.replaceChildren(cancel, status('Starting mic'))
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
  const parts: Blob[] = []
  let send: boolean | undefined
  try {
    if (signal.aborted) return
    const recorder = new MediaRecorder(stream, { mimeType: type })
    const meter = el('time')
    const wave = motion.matches ? el('canvas') : undefined
    wave?.setAttribute('aria-hidden', 'true')
    function stop(submit = false) {
      if (recorder.state === 'inactive') return
      send = submit
      recorder.stop()
      onStop()
    }
    signal.addEventListener('abort', () => stop(), { once: true })
    const finish = mode === 'dictate'
      ? button('Send dictation', () => stop(true), ArrowUp)
      : button('Attach', stop)
    finish.className = mode === 'dictate' ? 'primary' : 'attach'
    if (mode === 'attach') finish.setAttribute('aria-label', 'Attach recording')
    if (destination) {
      finish.title = 'Send dictation to ' + destination
      finish.ariaDescription = destination
    }
    bar.replaceChildren(cancel, wave ?? status('Recording'), meter, finish)
    const stopWaveform = wave && waveform(stream, wave)
    const timer = clock(meter, stop)
    await new Promise<void>((resolve, reject) => {
      recorder.ondataavailable = (e) => parts.push(e.data)
      recorder.onerror = () => reject(Error('Recording interrupted.'))
      recorder.onstop = () => resolve()
      recorder.start()
    }).finally(() => {
      clearInterval(timer)
      stopWaveform?.()
    })
  } finally {
    stream.getTracks().forEach((track) => track.stop())
  }
  if (send === undefined || signal.aborted) return
  const mime = type.split(';')[0]
  if (mode === 'attach') {
    const extension = mime === 'audio/mp4' ? 'm4a' : mime === 'audio/webm' ? 'weba' : 'ogg'
    return new File(parts, 'Recording.' + extension, { type: mime })
  }
  cancel.ariaLabel = cancel.title = 'Cancel transcription'
  bar.replaceChildren(cancel, status('Transcribing'))
  const response = await api('dictate', new Blob(parts, { type: mime }), signal)
  if (signal.aborted) return
  const text = response.text?.trim()
  if (!text) throw Error('No speech detected.')
  return { text, send }
}
