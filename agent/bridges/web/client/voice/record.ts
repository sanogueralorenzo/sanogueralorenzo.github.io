import { MessageCircleMore, Mic, X } from 'lucide'
import { clock, record as capture, waveform } from '../../../../../voice/web'
import { currentDraft } from '../composer/drafts'
import { api } from '../connection'
import { button, el, icon } from '../ui'

export type Recording = { mode: 'attach' } | {
  mode: 'dictate'
  mic: HTMLButtonElement
  onTranscript: (text: string) => Promise<void>
}

export async function record(
  target: Recording,
  bar: HTMLElement,
  controller: AbortController,
  onStop: () => void,
) {
  const { signal } = controller
  const cancel = button('Cancel recording', () => controller.abort(), X)
  const mic = target.mode === 'dictate' ? target.mic : undefined
  const wave = el('span', 'voice-bars')
  wave.setAttribute('aria-hidden', 'true')
  if (mic) {
    const start = mic.onclick
    mic.before(cancel)
    mic.disabled = true
    mic.ariaLabel = mic.title = 'Starting mic'
    signal.addEventListener('abort', () => {
      cancel.remove()
      mic.classList.remove('processing')
      icon(mic, 'Dictate', Mic)
      mic.onclick = start
      mic.disabled = false
    }, { once: true })
  } else {
    const status = el('div', 'record-status', 'Starting mic')
    status.setAttribute('role', 'status')
    bar.replaceChildren(cancel, status)
  }
  let timer: number | undefined
  let stopWaveform: (() => void) | undefined
  let send = false
  const audio = await capture(signal, (stream, stop) => {
    if (mic) {
      const finish = () => {
        send = true
        mic.disabled = true
        stop()
      }
      mic.replaceChildren(wave)
      mic.ariaLabel = mic.title = 'Send dictation'
      mic.onclick = finish
      mic.disabled = false
      timer = window.setTimeout(finish, 120000)
    } else {
      const meter = el('time')
      const finish = button('Attach', stop)
      finish.className = 'attach'
      const status = bar.querySelector('.record-status')!
      status.replaceChildren(wave, meter)
      status.ariaLabel = 'Recording'
      bar.append(finish)
      timer = clock(meter, stop)
    }
    stopWaveform = waveform(stream, wave)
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
  if (!send) throw Error('Recording interrupted.')
  cancel.ariaLabel = cancel.title = 'Cancel transcription'
  target.mic.classList.add('processing')
  icon(target.mic, 'Sending dictation', MessageCircleMore)
  const response = await api('dictate', audio, signal)
  if (signal.aborted) return
  const text = response.text?.trim()
  if (!text) throw Error('No speech detected.')
  await currentDraft().picking
  if (signal.aborted) return
  cancel.remove()
  await target.onTranscript(text)
}
