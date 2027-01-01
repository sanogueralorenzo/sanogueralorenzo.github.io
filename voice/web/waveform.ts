export function waveform(stream: MediaStream, meter: HTMLElement) {
  const bars = Array.from({ length: 4 }, () => document.createElement('i'))
  meter.replaceChildren(...bars)
  if (!window.AudioContext) return
  const audio = new AudioContext()
  const analyser = audio.createAnalyser()
  analyser.fftSize = 1024
  audio.createMediaStreamSource(stream).connect(analyser)
  const samples = new Float32Array(analyser.fftSize)
  const levels = new Float32Array(bars.length)
  const timer = window.setInterval(() => {
    analyser.getFloatTimeDomainData(samples)
    let peak = 0
    for (const sample of samples) peak = Math.max(peak, Math.abs(sample))
    levels.copyWithin(0, 1)
    levels[levels.length - 1] = Math.min(1, Math.sqrt(peak * 2))
    bars.forEach((bar, i) => { bar.style.height = 6 + Math.round(12 * levels[i]) + 'px' })
  }, 63)
  return () => {
    clearInterval(timer)
    void audio.close()
  }
}
