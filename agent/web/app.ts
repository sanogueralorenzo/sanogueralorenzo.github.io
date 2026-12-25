import { ArrowDown, Ellipsis, LogOut } from 'lucide'
import { api, watch, forget, type Row, type Updates } from './connection'
import { initComposer } from './composer'
import { message } from './messages'
import { $, icon, el, button, sheet, toast } from './ui'

const main = $('main'),
  feed = $('#feed'),
  earlier = $('#earlier'),
  jump = $('#jump'),
  settings = $('#settings'),
  active = $('#active')
const rows = new Map<string, Row>()
const share = new URL(location.href).searchParams.get('share')
let computer = '',
  loaded = false
document.addEventListener('pointerdown', ({ target }) => {
  const open = feed.querySelector('.revealed')
  if (open && target instanceof Node && !open.contains(target)) open.classList.remove('revealed')
})
feed.addEventListener('click', (event) => {
  if (event.pointerType !== 'touch' && matchMedia('(hover: hover)').matches) return
  const target = event.target
  if (!(target instanceof Element)) return
  const message = target.closest('[data-message]')
  if (target.closest('a, button')) message?.classList.remove('revealed')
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
  const before = main.scrollHeight
  if (data.computer) computer = data.computer
  if (data.reset && loaded && data.items.length && !data.items.some((r) => rows.has(r.id))) {
    feed.replaceChildren(earlier)
    rows.clear()
    loaded = false
  }
  if ((data.reset && !loaded) || prepend) earlier.hidden = !data.more
  for (const row of data.items) rows.set(row.id, row)
  for (const row of prepend ? data.items.reverse() : data.items) {
    const previous = document.getElementById('m-' + row.id)
    const node = message(row, rows.get(row.parent))
    if (previous) {
      const open = previous.querySelector<HTMLElement>('.revealed')?.dataset.message
      if (open) node.querySelector(`[data-message="${CSS.escape(open)}"]`)?.classList.add('revealed')
      previous.replaceWith(node)
    } else if (prepend) earlier.after(node)
    else feed.append(node)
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
  const working = [...rows.values()].filter((r) => r.state === 'working')
  active.hidden = !working.length
  active.textContent = working.some((r) => r.approval) ? 'Approval needed' : 'Working'
  active.onclick = () =>
    document
      .getElementById('m-' + (working.find((r) => r.approval) || working[0]).id)
      ?.scrollIntoView({ block: 'center' })
  $('#empty').hidden = !!rows.size
  if (prepend) main.scrollTop += main.scrollHeight - before
  else if (follow) bottom()
  loaded = true
}
earlier.onclick = async () => {
  try {
    render(await api('history', { before: feed.querySelector('article')!.id.slice(2) }), true)
  } catch (e) {
    toast(e)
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
  sheet('Agent', el('p', '', computer ? 'Connected to ' + computer : location.host), disconnect)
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
const saved = sessionStorage.getItem('host')
if (saved?.startsWith(location.origin + '/#') && !localStorage.device) {
  localStorage.device = saved.split('#')[1]
  sessionStorage.removeItem('host')
  sessionStorage.removeItem('openThread')
}
const code = location.hash.slice(1)
history.replaceState(null, '', '/')
if (code) void pair(code)
else if (localStorage.device) start()
else $('#pair').hidden = false
if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(toast)
