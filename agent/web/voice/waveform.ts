export function waveform(stream: MediaStream, canvas: HTMLCanvasElement) {
  canvas.height = 52
  const pen = canvas.getContext('2d')
  if (!pen || !window.AudioContext) return
  const audio = new AudioContext()
  const analyser = audio.createAnalyser()
  analyser.fftSize = 1024
  audio.createMediaStreamSource(stream).connect(analyser)
  const samples = new Float32Array(analyser.fftSize)
  const levels = new Float32Array(160)
  const color = getComputedStyle(canvas).color
  const timer = window.setInterval(() => {
    analyser.getFloatTimeDomainData(samples)
    let peak = 0
    for (const sample of samples) peak = Math.max(peak, Math.abs(sample))
    levels.copyWithin(0, 1)
    levels[levels.length - 1] = Math.min(1, Math.sqrt(peak * 2))
    const width = canvas.clientWidth * 2
    if (canvas.width !== width) canvas.width = width
    pen.clearRect(0, 0, width, canvas.height)
    pen.fillStyle = color
    pen.beginPath()
    for (let i = 0; i < levels.length && i * 10 < width; i++) {
      const height = 5 + levels[levels.length - i - 1] * 39
      pen.roundRect(width - i * 10 - 5, (canvas.height - height) / 2, 5, height, 2.5)
    }
    pen.fill()
  }, 60)
  return () => {
    clearInterval(timer)
    void audio.close()
  }
}
