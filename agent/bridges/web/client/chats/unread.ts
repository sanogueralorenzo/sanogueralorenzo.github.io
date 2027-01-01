import { api } from '../connection'
import { isActive, type Card, type Chat, type Recent } from './types'
import { dialog } from '../ui'

const local = new Set<string>()
const opened = Date.now()
const reading = new Set<string>()

export function updateUnread(previous: readonly Recent[], rows: readonly Recent[]) {
  const bySession = new Map(previous.map(row => [row.session, row]))
  for (const row of rows) {
    if (row.state === 'stopped') local.delete(row.session)
    if (!row.session.startsWith('claude') || row.state !== 'ready') continue
    const before = bySession.get(row.session)
    if (before ? before.id !== row.id || before.state === 'working' : row.created >= opened)
      local.add(row.session)
  }
}

export function markVisibleRead(visible?: Card) {
  if (!visible?.id || document.hidden || dialog.open) return
  local.delete(visible.session)
  const revision = visible.unread
  if (!revision || reading.has(visible.session) || isActive(visible)) return
  reading.add(visible.session)
  api('markRead', { key: visible.id, expectedRevision: revision }).catch(() => {}).finally(() => {
    reading.delete(visible.session)
  })
}

export function isUnread(item: Pick<Recent, 'session' | 'state' | 'unread'> | Chat) {
  if ('session' in item) return item.state !== 'stopped' && !isActive(item) && (!!item.unread || local.has(item.session))
  return !item.working && (!!item.unread || local.has(item.key))
}
