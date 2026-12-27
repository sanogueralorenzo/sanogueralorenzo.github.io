import { Clock3, LogOut, Pin, PinOff, RefreshCw } from 'lucide'
import { api, forget } from '../connection'
import type { Row } from './types'
import { selectChat } from '../composer'
import { hasParkedDrafts } from '../composer/drafts'
import { bottom } from '../conversation'
import { button, confirmAction, dialog, el, sheet, toast } from '../ui'
import { notifications } from './notifications'
import type { Chats, ChangePin } from './index'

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

export function openSettings(read: () => Chats, change: ChangePin) {
  const { rows, current, computer, pins } = read()
  function latestChat() {
    const { rows, current } = read()
    dialog.close()
    if (rows[0] && current?.session !== rows[0].session) selectChat(rows[0].session)
    else bottom()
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
    ...(current ? [pinAction(current, pins.some(p => p.key === current.session), change)] : []),
    notifications(),
    button('Refresh', () => {
      if (!hasParkedDrafts()) return location.reload()
      confirmAction('Refresh', 'Refreshing will discard unsent drafts in other chats.', () => location.reload())
    }, RefreshCw, true),
    disconnect,
  )
}
