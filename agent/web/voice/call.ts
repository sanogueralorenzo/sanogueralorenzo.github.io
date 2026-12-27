import { ImagePlus, Mic, MicOff, PhoneOff } from 'lucide'
import { chooseImage, previewImage } from './image'
import { events, post } from '../connection'
import { button, el, icon, toast } from '../ui'

export async function call(key: string | undefined, bar: HTMLElement, controller: AbortController) {
  if (!window.RTCPeerConnection) throw Error('Voice calls require WebRTC.')
  const { signal } = controller
  const peer = new RTCPeerConnection()
  const channel = peer.createDataChannel('oai-events')
  const receiver = new Audio()
  receiver.muted = true
  const audio = new AudioContext()
  const playback = audio.createGain()
  playback.gain.value = 0.5
  playback.connect(audio.destination)
  let incoming: MediaStreamAudioSourceNode | undefined
  const status = el('span')
  status.setAttribute('role', 'status')
  status.setAttribute('aria-label', 'Connecting')
  let track: MediaStreamTrack | undefined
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
  const mute = button('Mute microphone', () => {
    if (!track) return
    track.enabled = !track.enabled
    mute.ariaPressed = String(!track.enabled)
    if (track.enabled) icon(mute, 'Mute microphone', Mic)
    else icon(mute, 'Unmute microphone', MicOff)
  }, Mic)
  mute.ariaPressed = 'false'
  const photo = button('Share image', async () => {
    if (!track || !key || signal.aborted) return
    const enabled = track.enabled
    choosing = true
    track.enabled = false
    try {
      const file = await chooseImage(signal)
      if (file && !signal.aborted) previewImage(file, key, signal)
    } finally {
      choosing = false
      if (!signal.aborted) track.enabled = enabled
    }
  }, ImagePlus)
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && !choosing) end()
  }, { signal })
  const hangup = button('End call', () => end(), PhoneOff)
  hangup.className = 'hangup'
  bar.replaceChildren(status, hangup)
  hangup.focus({ preventScroll: true })
  signal.addEventListener('abort', () => {
    clearTimeout(timer)
    track?.stop()
    peer.close()
    receiver.pause()
    receiver.srcObject = null
    incoming?.disconnect()
    void audio.close()
  }, { once: true })
  deadline()
  void audio.resume().catch(() => end('Could not play voice audio.'))
  const stream = await navigator.mediaDevices.getUserMedia({
    audio: { echoCancellation: true, noiseSuppression: true },
  })
  track = stream.getAudioTracks()[0]
  if (signal.aborted) return track.stop()
  track.onended = () => end('Microphone disconnected.')
  peer.addTrack(track, stream)
  peer.ontrack = ({ track }) => {
    if (signal.aborted || track.kind !== 'audio') return
    incoming?.disconnect()
    const stream = new MediaStream([track])
    receiver.srcObject = stream
    receiver.play().catch(() => end('Could not play voice audio.'))
    incoming = audio.createMediaStreamSource(stream)
    incoming.connect(playback)
  }
  peer.onconnectionstatechange = () => {
    if (['failed', 'disconnected', 'closed'].includes(peer.connectionState))
      end('Voice disconnected.')
  }
  channel.onopen = () => {
    if (signal.aborted) return
    ready = true
    deadline()
    status.replaceWith(mute, photo)
  }
  channel.onclose = () => end()
  channel.onerror = () => end('Voice connection lost.')
  const offer = await peer.createOffer()
  await peer.setLocalDescription(offer)
  const response = await post('voice', { key, sdp: offer.sdp }, signal)
  for await (const event of events<{ error?: string; sdp: string; session: string }>(response, () => ready && deadline())) {
    if (event.error) throw Error(event.error)
    key = event.session
    await peer.setRemoteDescription({ type: 'answer', sdp: event.sdp })
  }
  if (!ready) throw Error('Voice ended before connecting.')
}
