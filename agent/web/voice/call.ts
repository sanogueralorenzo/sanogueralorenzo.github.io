import { ImagePlus, Mic, MicOff, PhoneOff } from 'lucide'
import { chooseImage, previewImage } from './image'
import { playback } from './playback'
import { events, post } from '../connection'
import type { Route } from '../chats/types'
import { button, el, icon, toast } from '../ui'

export type CallTarget = { session?: string; route?: Route; onStart: (session: string) => void }

export async function call({ session: key, route, onStart }: CallTarget, bar: HTMLElement, controller: AbortController) {
  if (!window.RTCPeerConnection) throw Error('Voice calls require WebRTC.')
  const { signal } = controller
  const peer = new RTCPeerConnection()
  const channel = peer.createDataChannel('oai-events')
  const status = el('span')
  status.setAttribute('role', 'status')
  status.setAttribute('aria-label', 'Connecting')
  let timer = 0
  let ready = false
  let choosing = false
  function end(message?: string) {
    if (signal.aborted) return
    controller.abort()
    if (message) toast(message)
  }
  function deadline() {
    clearTimeout(timer)
    timer = window.setTimeout(() => {
      end(ready ? 'Lost contact with Agent.' : 'Voice connection timed out.')
    }, 35000)
  }
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && !choosing) end()
  }, { signal })
  const hangup = button('End call', () => end(), PhoneOff)
  hangup.className = 'hangup'
  bar.replaceChildren(status, hangup)
  hangup.focus({ preventScroll: true })
  signal.addEventListener('abort', () => {
    clearTimeout(timer)
    peer.close()
  }, { once: true })
  const speaker = playback(peer, channel, signal)
  deadline()
  const stream = await navigator.mediaDevices.getUserMedia({
    audio: { echoCancellation: true, noiseSuppression: true },
  })
  const [track] = stream.getAudioTracks()
  if (signal.aborted) return track.stop()
  signal.addEventListener('abort', () => track.stop(), { once: true })
  track.onended = () => end('Microphone disconnected.')
  peer.addTrack(track, stream)
  peer.onconnectionstatechange = () => {
    if (['failed', 'disconnected', 'closed'].includes(peer.connectionState))
      end('Voice disconnected.')
  }
  channel.onclose = () => end()
  channel.onerror = () => end('Voice connection lost.')
  const offer = await peer.createOffer()
  await peer.setLocalDescription(offer)
  const response = await post('voice', { key, route, sdp: offer.sdp }, signal)
  for await (const event of events<{ error?: string; sdp: string; session: string }>(response, () => ready && deadline())) {
    if (event.error) throw Error(event.error)
    channel.onopen = () => connected(event.session)
    await peer.setRemoteDescription({ type: 'answer', sdp: event.sdp })
  }
  if (!ready) throw Error('Voice ended before connecting.')

  function connected(session: string) {
    if (signal.aborted) return
    ready = true
    deadline()
    if (!key) onStart(session)
    const mute = button('Mute microphone', () => {
      track.enabled = !track.enabled
      mute.ariaPressed = String(!track.enabled)
      if (track.enabled) icon(mute, 'Mute microphone', Mic)
      else icon(mute, 'Unmute microphone', MicOff)
    }, Mic)
    mute.ariaPressed = 'false'
    const photo = button('Share image', async () => {
      if (signal.aborted) return
      const enabled = track.enabled
      choosing = true
      track.enabled = false
      try {
        const file = await chooseImage(signal)
        if (file && !signal.aborted) previewImage(file, session, signal)
      } finally {
        choosing = false
        if (!signal.aborted) track.enabled = enabled
      }
    }, ImagePlus)
    status.replaceWith(mute, speaker, photo)
  }
}
