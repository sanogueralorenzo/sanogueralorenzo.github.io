import { MessageCircleMore, Mic, TextAlignStart, X } from 'lucide'
import { clock, record as capture, waveform } from '../../../../../voice/web'
import { currentDraft } from '../composer/drafts'
import { dictate } from '../connection'
import { button, el, icon } from '../ui'

export type Recording = { mode: 'attach' } | {
  mode: 'dictate'
  mic: HTMLButtonElement
  provider: string
  onTranscript: (text: string) => Promise<void>
}

function onHold(mic: HTMLButtonElement, signal: AbortSignal, shorten: () => void) {
  let timer: number | undefined
  const clear = () => clearTimeout(timer)
  signal.addEventListener('abort', clear, { once: true })
  mic.addEventListener('contextmenu', event => event.preventDefault(), { signal })
  mic.addEventListener('pointerleave', clear, { signal })
  mic.addEventListener('pointercancel', clear, { signal })
  mic.addEventListener('pointerup', clear, { signal })
  mic.addEventListener('pointerdown', event => {
    if (!event.isPrimary || event.button !== 0 || mic.disabled) return
    if (mic.hasPointerCapture(event.pointerId)) mic.releasePointerCapture(event.pointerId)
    const press = new AbortController()
    const options = { capture: true, signal: press.signal }
    document.addEventListener('pointerdown', () => press.abort(), options)
    document.addEventListener('click', click => {
      press.abort()
      if (click.detail && (signal.aborted || mic.disabled)) {
        click.preventDefault()
        click.stopImmediatePropagation()
      }
    }, options)
    timer = window.setTimeout(shorten, 500)
  }, { signal })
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
      mic.classList.remove('processing', 'shortening')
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
  let action: 'dictate' | 'shorten' | undefined
  const audio = await capture(signal, (stream, stop) => {
    if (mic) {
      const finish = (mode: 'dictate' | 'shorten') => {
        if (action || signal.aborted) return
        action = mode
        mic.disabled = true
        stop()
      }
      mic.replaceChildren(wave)
      mic.ariaLabel = mic.title = 'Tap to send or hold to shorten and send'
      mic.onclick = () => finish('dictate')
      onHold(mic, signal, () => finish('shorten'))
      mic.disabled = false
      timer = window.setTimeout(() => finish('dictate'), 600_000)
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
  }, mic ? 48_000 : undefined).finally(() => {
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
  if (!action) throw Error('Recording interrupted.')
  if (action === 'shorten') {
    cancel.ariaLabel = cancel.title = 'Cancel shortening'
    target.mic.classList.add('shortening')
    icon(target.mic, 'Shortening dictation', TextAlignStart)
  } else {
    cancel.ariaLabel = cancel.title = 'Cancel transcription'
    target.mic.classList.add('processing')
    icon(target.mic, 'Sending dictation', MessageCircleMore)
  }
  const response = await dictate(action, audio, target.provider, signal)
  if (signal.aborted) return
  const text = response.text?.trim()
  if (!text) throw Error('No speech detected.')
  await currentDraft().picking
  if (signal.aborted) return
  cancel.remove()
  await target.onTranscript(text)
}
