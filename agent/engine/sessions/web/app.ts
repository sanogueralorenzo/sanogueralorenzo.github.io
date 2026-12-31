import { native, android } from './native'
import { api } from './connection'
import { notifications } from './chats/notifications'
import { startChats } from './chats'
import { $, toast } from './ui'

if (!native) {
  localStorage.removeItem('draft')
  localStorage.removeItem('voice-history')
  localStorage.removeItem('historyEnabled')
}
const params = new URLSearchParams(location.search)

function start() {
  const viewport = window.visualViewport
  if (viewport) {
    const fit = () => {
      if (document.hidden) return
      const { height, offsetTop, scale } = viewport
      if (!height || scale !== 1) return
      document.body.classList.toggle('short', height < 500)
      if (android) {
        document.body.style.height = 'var(--screen)'
        document.body.style.maxHeight = 'var(--screen)'
      }
      document.body.style.setProperty('--screen', height + 'px')
      document.body.style.setProperty('--top', offsetTop + 'px')
    }
    fit()
    viewport.addEventListener('resize', fit)
    viewport.addEventListener('scroll', fit)
    window.addEventListener('pageshow', fit)
    document.addEventListener('visibilitychange', fit)
  }
  $('#sessions').hidden = $('main').hidden = $('footer').hidden = false
  $('#pair').hidden = true
  startChats(params)
  if (!native) notifications()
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
if (native) start()
else if (code) void pair(code)
else if (localStorage.device) start()
else $('#pair').hidden = false
if (!native && 'serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(toast)
