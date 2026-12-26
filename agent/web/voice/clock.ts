export function clock(meter: HTMLTimeElement, tick?: (seconds: number) => void) {
  const start = performance.now()
  meter.textContent = '0:00'
  return window.setInterval(() => {
    const seconds = Math.floor((performance.now() - start) / 1000)
    meter.textContent = Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0')
    tick?.(seconds)
  }, 1000)
}
