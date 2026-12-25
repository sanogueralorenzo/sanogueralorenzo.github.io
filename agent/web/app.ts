import { ArrowDown, Ellipsis, LogOut } from 'lucide'
import { api, watch, forget, type Row, type Updates } from './connection'
import { initComposer } from './composer'
import { renderQueues } from './queue'
import { setPins, threadButton } from './pins'
import { notifications } from './notifications'
import { message, showReference } from './messages'
import { $, icon, el, button, sheet, toast, dialog } from './ui'

const main = $('main'),
  feed = $('#feed'),
  earlier = $<HTMLButtonElement>('#earlier'),
  jump = $('#jump'),
  settings = $('#settings'),
  active = $('#active')
const rows = new Map<string, Row>()
const share = new URL(location.href).searchParams.get('share')
let computer = '',
  loaded = false,
  expanded = false,
  cursor = '',
  attention = new URL(location.href).searchParams.get('message')
function locate() {
  if (!loaded || !attention || document.hidden) return
  void showReference(attention).catch(toast)
  attention = null
}
navigator.serviceWorker?.addEventListener('message', (e) => {
  attention = e.data.message
  locate()
})
document.addEventListener('pointerdown', ({ target }) => {
  const open = feed.querySelector('.revealed')
  if (open && target instanceof Node && !open.contains(target)) open.classList.remove('revealed')
})
feed.addEventListener('click', (event) => {
  if (event.pointerType !== 'touch' && matchMedia('(hover: hover)').matches) return
  const target = event.target
  if (!(target instanceof Element)) return
  const message = target.closest('[data-message]')
  if (target.closest('a, button, video, audio')) message?.classList.remove('revealed')
  else if (getSelection()?.isCollapsed) message?.classList.toggle('revealed')
})
function bottom() {
  main.scrollTop = main.scrollHeight
}
function nearBottom() {
  return main.scrollHeight - main.scrollTop - main.clientHeight < 90
}
function render(data: Updates, prepend = false) {
  const follow = nearBottom() || !loaded
  const before = main.scrollHeight - main.scrollTop
  if (data.pins) setPins(data.pins)
  if (data.computer) computer = data.computer
  if (data.reset && loaded && (!data.before || !rows.has(data.before))) {
    feed.replaceChildren(earlier)
    rows.clear()
    expanded = false
  }
  if (data.reset) {
    for (const row of rows.values()) row.queue = undefined
  }
  for (const row of data.items) {
    const old = rows.get(row.id)
    if (prepend && old) continue
    if (row.answer === undefined) {
      if (!old) continue
      row.answer = old.answer
    }
    rows.set(row.id, row)
    const previous = document.getElementById('m-' + row.id)
    const node = message(
      row,
      rows.get(row.parent),
      previous || undefined,
      old?.answer === row.answer,
    )
    node.dataset.seq = String(row.seq)
    if (previous) {
      const open = previous.querySelector<HTMLElement>('.revealed')?.dataset.message
      if (open)
        node.querySelector(`[data-message="${CSS.escape(open)}"]`)?.classList.add('revealed')
      previous.replaceWith(node)
    } else {
      let next = earlier.nextElementSibling
      while (next && Number(next.getAttribute('data-seq')) < row.seq) next = next.nextElementSibling
      feed.insertBefore(node, next)
    }
  }
  if (prepend) expanded = true
  if (prepend || (!expanded && (data.reset || (follow && cursor !== data.before)))) {
    earlier.hidden = !data.more
    cursor = data.before || data.items[0]?.id
    const first = rows.get(cursor)
    if (!expanded && first) {
      for (const [id, row] of rows) {
        if (
          row.seq >= first.seq ||
          row.state === 'working' ||
          row.state === 'reconnecting' ||
          row.queue?.length
        )
          continue
        rows.delete(id)
        document.getElementById('m-' + id)?.remove()
      }
    }
  }
  for (const reaction of feed.querySelectorAll<HTMLElement>('[data-reaction]')) {
    const like = document
      .getElementById('m-' + reaction.dataset.reaction)
      ?.querySelector<HTMLButtonElement>('.like')
    if (like) {
      like.disabled = true
      like.hidden = false
      like.title = 'Go ahead sent'
      like.setAttribute('aria-label', like.title)
    }
  }
  const messages = [...rows.values()]
  renderQueues(messages)
  const working = messages.filter((r) => r.state === 'working')
  active.hidden = !working.length
  active.textContent = working.some((r) => r.approval)
    ? 'Approval needed'
    : working.length > 1
      ? working.length + ' working'
      : 'Working'
  active.onclick = () => {
    const jumpTo = (row: Row) => {
      dialog.close()
      document.getElementById('m-' + row.id)?.scrollIntoView({ block: 'center' })
    }
    if (working.length === 1) return jumpTo(working[0])
    sheet(
      'In progress',
      ...working.map((r) =>
        threadButton(
          r.session,
          r.approval ? { title: 'Approval · ' + r.title, project: r.project } : r,
          () => jumpTo(r),
        ),
      ),
    )
  }
  $('#empty').hidden = !!rows.size
  if (prepend) main.scrollTop = main.scrollHeight - before
  else if (follow) {
    bottom()
    const last = data.items.at(-1)
    if (!data.reset && last?.answer && feed.lastElementChild?.id === 'm-' + last.id) {
      const answer = feed.lastElementChild.querySelector('.answer')
      if (answer && answer.getBoundingClientRect().top < main.getBoundingClientRect().top)
        answer.scrollIntoView({ block: 'start' })
    }
  }
  loaded = true
  locate()
}
earlier.onclick = async () => {
  try {
    earlier.disabled = true
    render(await api('history', { before: cursor }), true)
  } catch (e) {
    toast(e)
  } finally {
    earlier.disabled = false
  }
}
main.onscroll = () => {
  jump.hidden = nearBottom()
}
icon(jump, 'Latest messages', ArrowDown)
jump.onclick = bottom
icon(settings, 'Settings', Ellipsis)
settings.onclick = () => {
  const disconnect = button(
    'Disconnect this device',
    async () => {
      await api('disconnect')
      forget()
    },
    LogOut,
    true,
  )
  sheet(
    'Agent',
    el('p', '', computer ? 'Connected to ' + computer : location.host),
    notifications(),
    disconnect,
  )
}
function start() {
  main.hidden = $('footer').hidden = settings.hidden = false
  $('#pair').hidden = true
  watch(render, (value) => {
    const status = $('#status')
    status.textContent = value
    status.hidden = !value
  })
  initComposer(share).catch(toast)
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
