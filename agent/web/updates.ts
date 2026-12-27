import { hasUnsentDrafts } from './composer/drafts'
import { $, dialog } from './ui'

export function autoReload(ready: Promise<void>) {
  return async (response: Response, signal: AbortSignal) => {
    const version = response.headers.get('x-agent-ui')
    if (!version || version === document.documentElement.dataset.version) return
    await ready
    if (signal.aborted) return

    let timer = 0
    function reload() {
      if (document.hidden || !navigator.onLine || dialog.open || document.querySelector(':popover-open') || !$('#record').hidden) return
      if (hasUnsentDrafts() || document.activeElement?.matches('input, textarea')) return
      for (const media of document.querySelectorAll<HTMLMediaElement>('audio, video')) {
        if (!media.paused) return
      }
      location.reload()
    }
    function schedule() {
      clearTimeout(timer)
      timer = window.setTimeout(reload, 1500)
    }
    const composer = new MutationObserver(schedule)
    composer.observe($('#composer'), { subtree: true, attributes: true, attributeFilter: ['hidden', 'disabled'] })
    for (const event of ['pointerdown', 'keydown', 'input', 'focusout', 'scroll', 'pause', 'close'])
      document.addEventListener(event, schedule, { capture: true, passive: true, signal })
    signal.addEventListener('abort', () => {
      composer.disconnect()
      clearTimeout(timer)
    }, { once: true })
    schedule()
  }
}
