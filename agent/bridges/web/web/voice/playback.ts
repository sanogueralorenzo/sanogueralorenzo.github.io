import { Volume2, VolumeX } from 'lucide'
import { voiceReply } from '../conversation'
import { button, icon, toast } from '../ui'

export function playback(peer: RTCPeerConnection, channel: RTCDataChannel, signal: AbortSignal) {
  const receiver = new Audio()
  receiver.muted = true
  const audio = new AudioContext()
  const output = audio.createGain()
  output.connect(audio.destination)
  let incoming: MediaStreamAudioSourceNode | undefined
  let muted = false
  let reply: HTMLElement | undefined
  let last = 0

  function silent() {
    return muted || audio.state !== 'running'
  }

  const speaker = button('Mute speaker', () => {
    muted = !silent()
    reply = undefined
    update()
    resume()
  }, Volume2)

  function update() {
    output.gain.value = muted ? 0 : 0.5
    speaker.ariaPressed = String(silent())
    if (silent()) icon(speaker, 'Unmute speaker', VolumeX)
    else icon(speaker, 'Mute speaker', Volume2)
  }

  function resume() {
    if (muted || signal.aborted || document.hidden) return
    if (audio.state !== 'running') void audio.resume().catch(() => toast('Tap the speaker to resume audio.'))
    if (receiver.srcObject && receiver.paused)
      void receiver.play().catch(() => toast('Could not play voice audio.'))
  }

  audio.onstatechange = () => {
    update()
    resume()
  }
  document.addEventListener('visibilitychange', resume, { signal })
  peer.ontrack = ({ track }) => {
    if (signal.aborted || track.kind !== 'audio') return
    incoming?.disconnect()
    const stream = new MediaStream([track])
    receiver.srcObject = stream
    incoming = audio.createMediaStreamSource(stream)
    incoming.connect(output)
    track.onunmute = resume
    resume()
  }
  channel.onmessage = ({ data }) => {
    if (signal.aborted || !silent() || typeof data !== 'string') return
    const event = parseEvent(data)
    if (event?.type !== 'output_transcript.added' || typeof event.item?.text !== 'string') return
    if (event.start_ms - last > 1200) reply = undefined
    last = event.end_ms
    reply = voiceReply(reply, event.item.text)
  }
  signal.addEventListener('abort', () => {
    audio.onstatechange = null
    receiver.pause()
    receiver.srcObject = null
    incoming?.disconnect()
    void audio.close()
  }, { once: true })
  update()
  resume()
  return speaker
}

function parseEvent(data: string) {
  try {
    return JSON.parse(data)
  } catch {
    return null
  }
}
