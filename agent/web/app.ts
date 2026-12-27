import { Activity, ArrowLeft, CircleAlert, Clock3, EllipsisVertical, LogOut, RefreshCw, Settings } from 'lucide'
import { api, watch, forget, type Row, type Updates } from './connection'
import { call, cancel, followChat, initComposer, newChatRoute, selectedSession, selectChat } from './composer'
import { hasParkedDrafts } from './drafts'
import { renderGoal } from './goal'
import { renderQueues } from './queue'
import { pinAction, renderChats, settings, setPins, setDestinations } from './chats'
import { notifications } from './notifications'
import { autoReload } from './updates'
import { showReference } from './messages'
import { bottom, renderConversation } from './conversation'
import { $, icon, el, button, confirmAction, sheet, toast, dialog, mobile, threadButton } from './ui'

const main = $('main'),
  active = $('#active')
let rows: Row[] = []
let focused: Row | undefined
let restoring: string | undefined
const share = new URL(location.href).searchParams.get('share')
let computer = '',
  loaded = false,
  attention = new URL(location.href).searchParams.get('message')
function locate() {
  if (!loaded || !attention || document.hidden) return
  const row = rows.find((r) => r.id === attention)
  if (row && row !== focused && !newChatRoute() && $('#record').hidden) selectChat(row)
  else void showReference(attention).catch(toast)
  attention = null
}
navigator.serviceWorker?.addEventListener('message', (e) => {
  attention = e.data.message
  locate()
})
function latestChat() {
  dialog.close()
  if (rows[0] && focused?.session !== rows[0].session) selectChat(rows[0])
  else bottom()
}
function focusChat(force = false, extra?: Row) {
  const target = selectedSession() || (newChatRoute() ? undefined : focused?.session)
  const selected = target
    ? rows.find((r) => r.session === target) || extra || (focused?.session === target ? focused : undefined)
    : newChatRoute() ? undefined : rows[0]
  if (target && !selected && loaded && restoring !== target) {
    restoring = target
    api('chat', { key: target })
      .then((row: Row) => {
        if (selectedSession() === target) focusChat(true, row)
      })
      .catch(toast)
  }
  if (selected || !target) restoring = undefined
  const previous = focused
  focused = selected
  followChat(selected)
  renderChats(rows, selected)
  renderGoal(selected)
  renderQueues(rows, selected)
  renderActivity()
  $('#empty').hidden = !!selected || !!target
  renderConversation(selected, previous, force)
}
function render(data: Updates) {
  if (data.destinations) setDestinations(data.destinations)
  if (data.pins) setPins(data.pins)
  if (data.computer) computer = data.computer
  const updated = new Map(rows.map((row) => [row.id, row]))
  for (const row of data.items) {
    row.answer ??= updated.get(row.id)?.answer || ''
    updated.set(row.id, row)
  }
  rows = data.recent.flatMap((id) => updated.get(id) || [])
  const first = !loaded
  loaded = true
  focusChat(first)
  locate()
}
function renderActivity() {
  const working = rows.filter((r) => r.state === 'working' && r.session !== focused?.session)
  active.hidden = !working.length
  if (!working.length) {
    active.onclick = null
    return
  }
  const approval = working.some((r) => r.approval)
  const label = approval ? 'Approval needed' : working.length + ' working'
  icon(active, label, approval ? CircleAlert : Activity)
  active.append(label)
  active.onclick = () => {
    if (working.length === 1) return selectChat(working[0])
    sheet(
      'In progress',
      ...working.map((r) =>
        threadButton(
          r.session,
          r.approval ? { title: 'Approval · ' + r.title, project: r.project } : r,
          () => {
            dialog.close()
            selectChat(r)
          },
        ),
      ),
    )
  }
}
function layoutNavigation() {
  icon(cancel, 'Cancel new chat', ArrowLeft)
  icon(settings, 'Settings', mobile.matches ? Settings : EllipsisVertical)
  if (mobile.matches) {
    cancel.remove()
    cancel.append('Back')
    $('#dock').append(active)
    call.remove()
    settings.remove()
    settings.append('Settings')
  } else {
    $('header').prepend(cancel)
    $('header').append(active, call, settings)
  }
}
settings.onclick = () => {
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
    ...(focused ? [pinAction(focused)] : []),
    notifications(),
    button('Refresh', () => {
      if (!hasParkedDrafts()) return location.reload()
      confirmAction('Refresh', 'Refreshing will discard unsent drafts in other chats.', () => location.reload())
    }, RefreshCw, true),
    disconnect,
  )
}
function start() {
  layoutNavigation()
  mobile.addEventListener('change', layoutNavigation)
  main.hidden = $('footer').hidden = settings.hidden = false
  $('#pair').hidden = true
  $('footer').prepend($('#toast'))
  const viewport = window.visualViewport
  if (viewport) {
    const fit = () => {
      if (document.hidden || !viewport.height || viewport.scale !== 1) return
      document.body.classList.toggle('short', viewport.height < 500)
      document.body.style.setProperty('--screen', viewport.height + 'px')
      document.body.style.setProperty('--top', viewport.offsetTop + 'px')
    }
    fit()
    viewport.addEventListener('resize', fit)
    viewport.addEventListener('scroll', fit)
    window.addEventListener('pageshow', fit)
    document.addEventListener('visibilitychange', fit)
  }
  const ready = initComposer(share, (row) => focusChat(true, row)).catch(toast)
  watch(
    render,
    (value) => {
      const status = $('#status')
      status.textContent = value
      status.hidden = !value
    },
    autoReload(ready),
  )
}
async function pair(code: string) {
  try {
    const result = await api('pair', { code })
    localStorage.device = result.token
    start()
  } catch (e) {
    $('#pair').hidden = false
    toast(e)
  }
}
$('#link').onsubmit = (e) => {
  e.preventDefault()
  try {
    const link = new URL($<HTMLInputElement>('#link input').value.trim())
    if (link.origin !== location.origin || !link.hash) throw Error()
    void pair(link.hash.slice(1))
  } catch {
    toast('Open the link on the same Agent website.')
  }
}
const code = location.hash.slice(1)
history.replaceState(null, '', '/')
if (code) void pair(code)
else if (localStorage.device) start()
else $('#pair').hidden = false
if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(toast)
