import { Mic, MicOff, PhoneOff } from 'lucide'
import { events, post } from './connection'
import { button, el, icon, toast } from './ui'
import { waveform } from './waveform'

export async function startVoice(key: string | undefined, bar: HTMLElement, call: AbortController) {
  if (!navigator.mediaDevices?.getUserMedia || !window.RTCPeerConnection)
    throw Error('Voice calls require HTTPS, WebRTC and microphone access.')
  const { signal } = call
  const peer = new RTCPeerConnection()
  const channel = peer.createDataChannel('oai-events')
  const audio = new Audio()
  const wave = el('canvas')
  wave.setAttribute('aria-hidden', 'true')
  const status = el('span', 'voice-status', 'Connecting…')
  status.setAttribute('role', 'status')
  let track: MediaStreamTrack | undefined
  let stopWaveform: (() => void) | undefined
  let timer = 0
  let ready = false
  function end(message?: string) {
    if (signal.aborted) return
    call.abort()
    if (message) toast(message)
  }
  function heartbeat() {
    if (!ready) return
    clearTimeout(timer)
    timer = window.setTimeout(() => end('Lost contact with Agent.'), 20000)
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
  bar.replaceChildren(mute, status, wave, hangup)
  hangup.focus({ preventScroll: true })
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') end()
  }, { signal })
  signal.addEventListener('abort', () => {
    clearTimeout(timer)
    stopWaveform?.()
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
    stopWaveform = waveform(stream, wave)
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
