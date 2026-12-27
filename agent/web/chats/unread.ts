import { api } from '../connection'
import type { Recent, Row } from './types'
import { dialog } from '../ui'

const local = new Set<string>()
const opened = Date.now()
let reading = ''

export function updateUnread(previous: readonly Recent[], rows: readonly Recent[]) {
  const bySession = new Map(previous.map(row => [row.session, row]))
  for (const row of rows) {
    if (!row.session.startsWith('claude') || row.state !== 'ready') continue
    const before = bySession.get(row.session)
    if (before ? before.id !== row.id || before.state === 'working' : row.created >= opened)
      local.add(row.session)
  }
}

export function markVisibleRead(visible?: Row) {
  if (!visible || document.hidden || dialog.open) return
  local.delete(visible.session)
  const revision = visible.unread
  if (!revision || reading === revision || visible.state === 'working' || visible.state === 'reconnecting') return
  reading = revision
  api('markRead', { key: visible.id, expectedRevision: revision }).catch(() => {
    if (reading === revision) reading = ''
  })
}

export function isUnread(key: string, revision?: string | null) {
  return !!revision || local.has(key)
}
