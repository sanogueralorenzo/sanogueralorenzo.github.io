import { api, watch } from './connection'
import { startChats } from './chats'
import { autoReload } from './updates'
import { $, toast } from './ui'

const params = new URLSearchParams(location.search)

function start() {
  $('main').hidden = $('footer').hidden = false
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
  const { ready, render } = startChats(params)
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
