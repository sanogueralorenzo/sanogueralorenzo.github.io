import { native } from '../native'
import { voiceHistory } from '../voice/history'
import { replyTo } from '../composer'
import { ChevronRight, Clock3, LogOut, Pin, PinOff, RefreshCw, SlidersHorizontal, createElement } from 'lucide'
import { api, forget } from '../connection'
import type { Chats, ChangePin, Destinations, Route, Row } from './types'
import { hasParkedDrafts } from '../composer/drafts'
import { button, confirmAction, dialog, el, nestedSheet, sheet, toast } from '../ui'
import { destinationLabel, destinationList } from './destinations'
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

export function renderDefaults(options: Destinations) {
  for (const field of ['provider', 'project'] as const) {
    const item = document.getElementById('default-' + field)
    if (!item) continue
    const { icon, label } = destinationLabel(field, options[field])
    item.replaceChildren(icon, field === 'provider' ? 'Provider' : 'Project', el('span', '', label), createElement(ChevronRight))
  }
}

export function openSettings(read: () => Chats, change: ChangePin, openModels: () => void) {
  const { rows, current, computer, pins, destinations } = read()
  function show() {
    openSettings(read, change, openModels)
  }
  function defaultSetting(field: keyof Route) {
    const item = button('', () => {
      const options = read().destinations
      if (!options) return
      const list = destinationList(options, field, async value => {
        if (value !== read().destinations?.[field]) await api('setDefault', { change: { [field]: value } })
        if (dialog.open && list.isConnected) show()
      })
      nestedSheet('Default ' + field, show, list)
    })
    item.id = 'default-' + field
    item.className = field === 'project' ? 'setting defaults-end' : 'setting'
    return item
  }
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
    ...(destinations ? [
      el('h3', 'defaults-heading', 'New chat defaults'),
      defaultSetting('provider'),
      defaultSetting('project'),
    ] : []),
    ...(rows.length ? [button('Latest chat', latestChat, Clock3, true)] : []),
    ...(current ? [
      button('Model and reasoning', openModels, SlidersHorizontal, true),
      pinAction(current, pins.some(p => p.key === current.session), change),
    ] : []),
    ...(native ? [] : [notifications(), button('Transcription history', () => voiceHistory(show), Clock3, true)]),
    button('Refresh', () => {
      if (!hasParkedDrafts()) return location.reload()
      confirmAction('Refresh', 'Refreshing will discard unsent drafts in other chats.', () => location.reload())
    }, RefreshCw, true),
    ...(native ? [] : [disconnect]),
  )
  if (destinations) renderDefaults(destinations)
}
