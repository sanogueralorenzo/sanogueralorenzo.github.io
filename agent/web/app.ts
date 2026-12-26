import { Activity, ArrowDown, CircleAlert, EllipsisVertical, History, LogOut, RefreshCw } from 'lucide'
import { api, watch, forget, type Row, type Updates } from './connection'
import { followChat, initComposer, newChatRoute, replyTarget, selectChat } from './composer'
import { hasParkedDrafts } from './drafts'
import { renderGoal } from './goal'
import { renderQueues } from './queue'
import { pinAction, renderChats, setPins, setDestinations } from './chats'
import { notifications } from './notifications'
import { autoReload } from './updates'
import { message, showReference } from './messages'
import { $, icon, el, button, confirmAction, sheet, toast, dialog, threadButton } from './ui'

const main = $('main'),
  home = $<HTMLButtonElement>('#home'),
  conversation = $('#conversation'),
  historyToggle = $<HTMLButtonElement>('#history'),
  past = $('#past'),
  current = $('#current'),
  earlier = $<HTMLButtonElement>('#earlier'),
  jump = $('#jump'),
  settings = $('#settings'),
  active = $('#active')
let rows: Row[] = []
let focused: Row | undefined
let restoring: string | undefined
const share = new URL(location.href).searchParams.get('share')
let computer = '',
  loaded = false,
  older: Row[] = [],
  attention = new URL(location.href).searchParams.get('message')
function locate() {
  if (!loaded || !attention || document.hidden) return
  const row = rows.find((r) => r.id === attention)
  if (row && row !== focused && !replyTarget() && !newChatRoute()) selectChat(row)
  else void showReference(attention).catch(toast)
  attention = null
}
navigator.serviceWorker?.addEventListener('message', (e) => {
  attention = e.data.message
  locate()
})
home.onclick = () => {
  if (focused?.session !== rows[0].session) return selectChat(rows[0])
  collapse()
  bottom()
}
function bottom() {
  main.scrollTop = main.scrollHeight
}
function nearBottom() {
  return main.scrollHeight - main.scrollTop - main.clientHeight < 90
}
function collapse() {
  older = []
  earlier.hidden = true
  past.replaceChildren()
  toggleLabel(false)
}
function focusChat(force = false, extra?: Row) {
  const target = replyTarget() || (!force && older.length ? focused?.session : undefined)
  const selected = target
    ? rows.find((r) => r.session === target) || extra || (focused?.session === target ? focused : undefined)
    : newChatRoute() ? undefined : rows[0]
  if (target && !selected && loaded && restoring !== target) {
    restoring = target
    api('chat', { key: target })
      .then((row: Row) => {
        if (replyTarget() === target) focusChat(true, row)
      })
      .catch(toast)
  }
  if (selected || !target) restoring = undefined
  const changed = focused?.id !== selected?.id
  const follow = nearBottom() || force
  const previous = focused
  focused = selected
  followChat(selected)
  renderChats(rows, selected)
  renderGoal(selected)
  renderQueues(rows, selected)
  renderActivity()
  conversation.hidden = !selected
  $('#empty').hidden = !!selected || !!target
  if (!selected) {
    jump.hidden = true
    collapse()
    delete current.dataset.session
    current.replaceChildren()
    historyToggle.hidden = true
    return
  }
  if (changed) collapse()
  historyToggle.hidden = !selected.earlier
  current.dataset.session = selected.session
  if (previous !== selected) {
    const old = changed ? undefined : current.querySelector('article') || undefined
    const node = message(
      selected,
      older.find((row) => row.id === selected.parent),
      old,
      previous?.answer === selected.answer,
    )
    current.replaceChildren(node)
  }
  if (follow && (previous !== selected || force)) {
    bottom()
    const answer = current.querySelector('.answer')
    if (answer) {
      const offset = answer.getBoundingClientRect().top - main.getBoundingClientRect().top
      if (offset < 0) main.scrollTop += offset
    }
  }
  jump.hidden = nearBottom()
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
  home.disabled = !rows.length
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
  active.append(el('span', '', label), el('small', '', String(working.length)))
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
function toggleLabel(open: boolean) {
  const label = open ? 'Hide history' : 'Show history'
  historyToggle.ariaExpanded = String(open)
  icon(historyToggle, label, History)
  historyToggle.append(label)
}
historyToggle.onclick = () => {
  if (!older.length) return loadHistory()
  collapse()
  bottom()
}
earlier.onclick = loadHistory
async function loadHistory() {
  if (!focused) return
  const id = focused.id
  const before = older[0]?.id || id
  try {
    earlier.disabled = historyToggle.disabled = true
    const page: { items: Row[]; more: boolean } = await api('history', { before })
    if (focused?.id !== id || (older[0]?.id || id) !== before) return
    const first = past.firstElementChild
    const offset = first?.getBoundingClientRect().top || 0
    older = [...page.items, ...older]
    if (!older.length) {
      historyToggle.hidden = true
      return
    }
    const parents = new Map(page.items.map((row) => [row.id, row]))
    past.prepend(...page.items.map((row) => message(row, parents.get(row.parent))))
    earlier.hidden = !page.more
    toggleLabel(true)
    for (const reaction of conversation.querySelectorAll<HTMLElement>('[data-reaction]')) {
      const like = document
        .getElementById('m-' + reaction.dataset.reaction)
        ?.querySelector<HTMLButtonElement>('.like')
      if (like) {
        like.disabled = true
        like.title = 'Go ahead sent'
        like.setAttribute('aria-label', like.title)
      }
    }
    if (first) main.scrollTop += first.getBoundingClientRect().top - offset
    else main.scrollTop = 0
  } catch (e) {
    toast(e)
  } finally {
    earlier.disabled = historyToggle.disabled = false
  }
}
main.onscroll = () => {
  jump.hidden = nearBottom()
}
new ResizeObserver(() => {
  if (jump.hidden && focused && !older.length && !focused.answer) bottom()
  jump.hidden = nearBottom()
}).observe(main)
icon(jump, 'Latest messages', ArrowDown)
jump.onclick = bottom
icon(settings, 'Settings', EllipsisVertical)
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
  main.hidden = $('footer').hidden = settings.hidden = false
  $('#pair').hidden = true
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
