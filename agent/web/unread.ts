import { api, type Row } from './connection'
import { dialog } from './ui'

const local = new Set<string>()
const opened = Date.now()
let reading = ''
let visible: Row | undefined

export function updateUnread(previous: Row[], rows: Row[], selected?: Row) {
  for (const row of rows) {
    if (row.codex || row.state !== 'ready' || !row.answer) continue
    const before = previous.find(item => item.session === row.session)
    if (before ? before.id !== row.id || before.state === 'working' : row.created >= opened)
      local.add(row.session)
  }
  visible = selected
  markVisibleRead()
}

function markVisibleRead() {
  if (!visible || document.hidden || dialog.open) return
  local.delete(visible.session)
  const revision = visible.unread
  if (!revision || reading === revision || visible.state === 'working' || visible.state === 'reconnecting') return
  reading = revision
  api('markRead', { key: visible.id, expectedRevision: revision }).catch(() => {
    if (reading === revision) reading = ''
  })
}

dialog.addEventListener('close', markVisibleRead)

export function isUnread(key: string, revision?: string | null) {
  return !!revision || local.has(key)
}
