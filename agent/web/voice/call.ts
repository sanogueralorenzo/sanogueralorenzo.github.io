import { Mic, MicOff, PhoneOff } from 'lucide'
import { clock } from './clock'
import { events, post } from '../connection'
import { button, el, icon, toast } from '../ui'

export async function call(key: string | undefined, bar: HTMLElement, controller: AbortController) {
  if (!window.RTCPeerConnection) throw Error('Voice calls require WebRTC.')
  const { signal } = controller
  const peer = new RTCPeerConnection()
  const channel = peer.createDataChannel('oai-events')
  const audio = new Audio()
  const duration = el('time')
  const status = el('span', 'voice-status', 'Connecting…')
  status.setAttribute('role', 'status')
  let track: MediaStreamTrack | undefined
  let elapsed = 0
  let timer = 0
  let ready = false
  function end(message?: string) {
    if (signal.aborted) return
    controller.abort()
    if (message) toast(message)
  }
  function heartbeat() {
    if (!ready) return
    clearTimeout(timer)
    timer = window.setTimeout(() => end('Lost contact with Agent.'), 35000)
  }
  const mute = button('Mute microphone', () => {
    if (!track) return
    track.enabled = !track.enabled
    status.textContent = track.enabled ? 'Listening' : 'Muted'
    if (track.enabled) icon(mute, 'Mute microphone', Mic)
    else icon(mute, 'Unmute microphone', MicOff)
  }, Mic)
  mute.disabled = true
  const hangup = button('End call', () => end(), PhoneOff)
  hangup.className = 'hangup'
  bar.replaceChildren(mute, status, duration, hangup)
  hangup.focus({ preventScroll: true })
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') end()
  }, { signal })
  signal.addEventListener('abort', () => {
    clearTimeout(timer)
    clearInterval(elapsed)
    track?.stop()
    peer.close()
    audio.pause()
    audio.srcObject = null
  }, { once: true })
  const stream = await navigator.mediaDevices.getUserMedia({
    audio: { echoCancellation: true, noiseSuppression: true },
  })
  track = stream.getAudioTracks()[0]
  if (signal.aborted) return track.stop()
  track.onended = () => end('Microphone disconnected.')
  peer.addTrack(track, stream)
  peer.ontrack = (e) => {
    audio.srcObject = new MediaStream([e.track])
    audio.play().catch(() => end('Could not play voice audio.'))
  }
  peer.onconnectionstatechange = () => {
    if (['failed', 'disconnected', 'closed'].includes(peer.connectionState))
      end('Voice disconnected.')
  }
  channel.onopen = () => {
    if (signal.aborted) return
    ready = true
    heartbeat()
    status.textContent = 'Listening'
    mute.disabled = false
    elapsed = clock(duration)
  }
  channel.onclose = () => end()
  channel.onerror = () => end('Voice connection lost.')
  timer = window.setTimeout(() => end('Voice connection timed out.'), 35000)
  const offer = await peer.createOffer()
  await peer.setLocalDescription(offer)
  const response = await post('voice', { key, sdp: offer.sdp }, signal)
  for await (const event of events<{ error?: string; sdp: string }>(response, heartbeat)) {
    if (event.error) throw Error(event.error)
    await peer.setRemoteDescription({ type: 'answer', sdp: event.sdp })
  }
  if (!ready) throw Error('Voice ended before connecting.')
}
