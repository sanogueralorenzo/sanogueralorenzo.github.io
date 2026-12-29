import { replyTo } from '../composer'
import { Clock3, LogOut, Pin, PinOff, RefreshCw, SlidersHorizontal } from 'lucide'
import { api, forget } from '../connection'
import type { Chats, ChangePin, Row } from './types'
import { hasParkedDrafts } from '../composer/drafts'
import { button, confirmAction, dialog, el, sheet, toast } from '../ui'
import { notifications } from './notifications'

function pinAction({ session, id }: Row, pinned: boolean, change: ChangePin) {
  return button(
    pinned ? 'Unpin conversation' : 'Pin conversation',
    async () => {
      dialog.close()
      await change(pinned ? session : id, !pinned)
      toast(pinned ? 'Conversation unpinned' : 'Conversation pinned')
    },
    pinned ? PinOff : Pin,
    true,
  )
}

export function openSettings(read: () => Chats, change: ChangePin, openModels: () => void) {
  const { rows, current, computer, pins } = read()
  function latestChat() {
    const { rows } = read()
    dialog.close()
    if (rows[0]) replyTo(rows[0].session)
  }
  const disconnect = button(
    'Disconnect this device',
    () => confirmAction('Disconnect this device', 'You’ll need a new pairing link to reconnect. Unsent drafts on this device will be removed.', async () => {
      await api('disconnect')
      forget()
    }),
    LogOut,
    true,
  )
  disconnect.className = 'danger'
  sheet(
    'Settings',
    el('p', 'connection', 'Connected to ' + (computer || location.host)),
    ...(rows.length ? [button('Latest chat', latestChat, Clock3, true)] : []),
    ...(current ? [
      button('Model and reasoning', openModels, SlidersHorizontal, true),
      pinAction(current, pins.some(p => p.key === current.session), change),
    ] : []),
    notifications(),
    button('Refresh', () => {
      if (!hasParkedDrafts()) return location.reload()
      confirmAction('Refresh', 'Refreshing will discard unsent drafts in other chats.', () => location.reload())
    }, RefreshCw, true),
    disconnect,
  )
}
