import { api, type Row } from '../connection'
import { markdown } from './format'
import { dialog, el, sheet } from '../ui'

async function load(panel: HTMLElement, key: string, working: boolean) {
  try {
    const updates: string[] = await api('progress', { key })
    if (!panel.isConnected || !dialog.open) return
    if (!updates.length) {
      if (!panel.querySelector('ol'))
        panel.replaceChildren(el('p', '', working ? 'No updates yet.' : 'No progress updates for this reply.'))
      return
    }
    const list = panel.querySelector('ol') || el('ol', 'progress-list')
    if (!list.isConnected) panel.replaceChildren(list)
    for (const update of updates.slice(list.childElementCount)) {
      const item = el('li')
      item.append(markdown(update, ''))
      list.append(item)
    }
  } catch {
    if (!panel.childElementCount) panel.append(el('p', '', 'Progress updates are unavailable.'))
  }
}

export function enableProgress(body: HTMLElement, { id: key, state }: Row) {
  const id = 'progress-' + key
  function open() {
    const panel = el('div')
    panel.id = id
    sheet('Progress updates', panel)
    void load(panel, key, state === 'working')
  }
  body.tabIndex = 0
  body.title = 'Show progress updates'
  body.setAttribute('aria-haspopup', 'dialog')
  body.onclick = event => {
    if (!getSelection()?.isCollapsed || !(event.target instanceof Element)) return
    if (!event.target.closest('a, button, pre, code, img, video, audio')) open()
  }
  body.onkeydown = event => {
    if (event.target === body && (event.key === 'Enter' || event.key === ' ')) {
      event.preventDefault()
      open()
    }
  }
  const panel = document.getElementById(id)
  if (panel && dialog.open) void load(panel, key, state === 'working')
}
