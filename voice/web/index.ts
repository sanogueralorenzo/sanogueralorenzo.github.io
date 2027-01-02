export { waveform } from './waveform'
export { clock } from './clock'

export async function record(
  signal: AbortSignal,
  ready: (stream: MediaStream, stop: () => void) => void,
  audioBitsPerSecond?: number,
) {
  if (!window.MediaRecorder) throw Error('Recording is unavailable in this browser.')
  const type = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/ogg;codecs=opus'].find(t =>
    MediaRecorder.isTypeSupported(t),
  )
  if (!type) throw Error('This browser cannot record a supported format.')
  if (signal.aborted) return
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
  try {
    if (signal.aborted) return
    const recorder = new MediaRecorder(stream, { mimeType: type, audioBitsPerSecond })
    const parts: Blob[] = []
    const stop = () => {
      if (recorder.state !== 'inactive') recorder.stop()
    }
    signal.addEventListener('abort', stop, { once: true })
    try {
      await new Promise<void>((resolve, reject) => {
        recorder.ondataavailable = e => parts.push(e.data)
        recorder.onerror = () => reject(Error('Recording interrupted.'))
        recorder.onstop = () => resolve()
        recorder.start()
        ready(stream, stop)
      })
    } finally {
      signal.removeEventListener('abort', stop)
    }
    if (!signal.aborted) return new Blob(parts, { type: type.split(';')[0] })
  } finally {
    stream.getTracks().forEach(track => track.stop())
  }
}
