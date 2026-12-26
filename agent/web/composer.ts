import {
  ArrowUp,
  AudioLines,
  Camera,
  createElement,
  FileText,
  Images,
  Keyboard,
  Mic,
  Phone,
  Plus,
  Reply,
  Video,
  X,
} from 'lucide'
import { api, type Row } from './connection'
import { capture, endCall, type Mode, voiceTarget } from './voice'
import { $, button, el, icon, toast, dialog, sheet, previewText } from './ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
const compose = $('#compose')
const fileBox = $('#file'),
  target = $('#target'),
  send = $<HTMLButtonElement>('#send')
const draft = JSON.parse(localStorage.draft || '{}')
let reply: {
  id?: string
  session?: string
  route?: string
  text?: string
  user?: boolean
} | undefined = draft.reply
let request: string | undefined = draft.request
let anchor: string | undefined = draft.session
let targetChanged: (row?: Row) => void
export function newChatRoute() {
  return reply?.route
}
export function replyTarget() {
  return voiceTarget() || reply?.session || anchor
}
let attachment: File | undefined
let submitting = false
let preview = ''
text.value = draft.text || ''
function layout() {
  const compact = !compose.hidden && !text.value && !attachment && target.hidden && document.activeElement !== text
  composer.classList.toggle('compact', compact)
  if (compact || compose.hidden) return
  text.style.height = 'auto'
  if (text.value) text.style.height = text.scrollHeight + 'px'
}
function write() {
  composer.classList.remove('compact')
  text.focus({ preventScroll: true })
  layout()
}
function refresh() {
  send.hidden = !text.value.trim() && !attachment
  send.disabled = submitting
  layout()
  localStorage.draft = JSON.stringify({ text: text.value, reply, request, session: anchor })
}
function currentSession() {
  return $('#current').dataset.session
}
function destination() {
  return newChatRoute() || replyTarget() || currentSession()
}
function changed() {
  request = undefined
  if (reply || (!text.value.trim() && !attachment)) anchor = undefined
  else anchor ??= currentSession()
  refresh()
}
function clearTarget() {
  reply = undefined
  anchor = undefined
  renderTarget()
  targetChanged()
  changed()
}
function renderTarget() {
  const route = reply?.route
  target.hidden = !route && !reply?.id
  if (target.hidden) return
  target.replaceChildren(
    createElement(route ? Plus : Reply),
    el('span', '', route ? 'New chat · ' + route : 'Reply · ' + reply?.text),
    button(route ? 'Cancel new chat' : 'Cancel reply', clearTarget, X),
  )
}
export function selectChat(row: Row) {
  reply = { session: row.session }
  focusReply(row)
}
export function respond(row: Row, user = false) {
  reply = {
    id: row.id,
    session: row.session,
    text: previewText(user ? row.text : row.answer),
    user,
  }
  focusReply()
}
function focusReply(row?: Row) {
  endCall()
  renderTarget()
  targetChanged(row)
  changed()
  if (!target.hidden) write()
}
async function encode(file: File) {
  const reader = new FileReader()
  return await new Promise<string>((resolve, reject) => {
    reader.onload = () => resolve(String(reader.result).split(',')[1])
    reader.onerror = () => reject(Error('Could not read the file.'))
    reader.readAsDataURL(file)
  })
}
async function attach(file?: File) {
  if (file) {
    const limit = /^(video|audio)\//.test(file.type) ? 24 : 6
    if (!file.size || file.size > limit * 1024 * 1024)
      throw Error('Choose a nonempty file up to ' + limit + ' MB.')
  }
  attachment = file
  URL.revokeObjectURL(preview)
  fileBox.replaceChildren()
  fileBox.hidden = !file
  if (file) {
    preview = URL.createObjectURL(file)
    if (file.type.startsWith('image/')) {
      const image = el('img')
      image.src = preview
      image.alt = ''
      fileBox.append(image)
    }
    if (file.type.startsWith('audio/')) {
      const player = el('audio')
      player.src = preview
      player.controls = true
      fileBox.append(player)
    } else fileBox.append(el('span', '', file.name))
    fileBox.append(button('Remove attachment', () => attach(), X))
  }
  changed()
  if (!window.caches) return
  const cache = await caches.open('draft')
  if (file)
    await cache.put(
      '/file',
      new Response(file, {
        headers: { 'Content-Type': file.type, 'X-Name': encodeURIComponent(file.name) },
      }),
    )
  else await cache.delete('/file')
}
export async function deliver(action: string, fields: object, id = crypto.randomUUID() as string) {
  const body = { ...fields, request: id }
  try {
    return await api(action, body)
  } catch (e) {
    if (e instanceof TypeError || e instanceof DOMException)
      return await api('receipt', { request: id })
    throw e
  }
}
async function submit() {
  if (submitting || (!text.value.trim() && !attachment)) return
  submitting = true
  request ??= crypto.randomUUID()
  refresh()
  const sending = request
  const file = attachment
  const fields = {
    text: text.value.trim(),
    route: reply?.route,
    key: reply?.id,
    session: reply?.id ? undefined : replyTarget() || currentSession(),
    replyToUser: reply?.user,
  }
  try {
    const shared = file
      ? { name: file.name, type: file.type || 'text/plain', data: await encode(file) }
      : undefined
    const result = await deliver('send', { ...fields, shared }, sending)
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    if (request === sending) {
      text.value = ''
      if (result.route) {
        reply = { route: result.route }
        anchor = undefined
        focusReply()
        return
      }
      text.blur()
      clearTarget()
      if (file) await attach()
    }
  } catch (e) {
    toast(e)
    if (
      !(e instanceof TypeError) &&
      !(e instanceof DOMException) &&
      !(e instanceof Error && e.message.startsWith('Delivery unconfirmed'))
    )
      request = undefined
  } finally {
    submitting = false
    refresh()
  }
}
function picker(label: string, accept: string, kind: typeof Camera, capture = false) {
  const input = el('input')
  input.type = 'file'
  input.accept = accept
  if (capture) input.setAttribute('capture', 'environment')
  input.onchange = () => {
    if (input.files?.[0]) attach(input.files[0]).catch(toast)
  }
  return button(
    label,
    () => {
      dialog.close()
      input.click()
    },
    kind,
    true,
  )
}
async function voice(mode: Mode) {
  if (submitting) return
  dialog.close()
  const key = destination()
  try {
    const result = await capture(mode, key, layout)
    if (!result) return
    if (result instanceof File) return await attach(result)
    text.value = [text.value.trimEnd(), result.text].filter(Boolean).join(' ')
    changed()
    if (result.send) {
      if (key === destination()) await submit()
      else toast('The chat changed. Review your dictation before sending.')
    }
  } catch (error) {
    toast(error)
  }
}
export async function initComposer(share: string | null, onTarget: (row?: Row) => void) {
  targetChanged = onTarget
  icon($('#attach'), 'Add attachment', Plus)
  icon($('#keyboard'), 'Type a message', Keyboard)
  icon($('#voice'), 'Start voice call', Phone)
  $('#voice').onclick = () => voice('call')
  icon($('#mic'), 'Dictate', Mic)
  icon(send, 'Send', ArrowUp)
  renderTarget()
  refresh()
  $('#keyboard').onclick = write
  $('#mic').onclick = () => voice('dictate')
  $('#attach').onclick = () =>
    sheet(
      'Add attachment',
      picker('Photo', 'image/*', Camera, true),
      picker('Video', 'video/*', Video, true),
      picker('Gallery', 'image/*,video/*', Images),
      picker('Files', 'image/*,audio/*,video/*,text/*,.pdf,.docx,.md,.json', FileText),
      button('Record audio', () => voice('attach'), AudioLines, true),
    )
  composer.onsubmit = (e) => {
    e.preventDefault()
    void submit()
  }
  text.oninput = changed
  compose.addEventListener('focusout', (e) => {
    if (!(e.relatedTarget instanceof Node && compose.contains(e.relatedTarget))) layout()
  })
  document.addEventListener('pointerdown', (e) => {
    if (document.activeElement === text && e.target instanceof Node && !composer.contains(e.target))
      text.blur()
  })
  compose.onmousedown = (e) => {
    if (document.activeElement === text && e.target !== text) e.preventDefault()
  }
  let width = 0
  new ResizeObserver(([entry]) => {
    if (entry.contentRect.width === width) return
    width = entry.contentRect.width
    if (width && text.value) layout()
  }).observe(text)
  const viewport = window.visualViewport
  if (viewport && matchMedia('(pointer: coarse)').matches) {
    let height = viewport.height
    viewport.addEventListener('resize', () => {
      if (viewport.height > height + 100 && !text.value && !attachment && !reply?.id) text.blur()
      height = viewport.height
    })
  }
  text.onkeydown = (e) => {
    if (e.key === 'Escape') {
      clearTarget()
      text.blur()
    }
    if (
      e.key === 'Enter' &&
      !e.isComposing &&
      !e.shiftKey &&
      (e.ctrlKey || e.metaKey || !matchMedia('(pointer:coarse)').matches)
    ) {
      e.preventDefault()
      void submit()
    }
  }
  document.addEventListener('paste', (e) => {
    const file = e.clipboardData?.files[0]
    if (file) {
      e.preventDefault()
      attach(file).catch(toast)
    }
  })
  document.addEventListener('dragover', (e) => e.preventDefault())
  document.addEventListener('drop', (e) => {
    e.preventDefault()
    if (e.dataTransfer?.files[0]) attach(e.dataTransfer.files[0]).catch(toast)
  })
  if (window.caches) {
    const cached = await (await caches.open('draft')).match('/file')
    if (cached) {
      const blob = await cached.blob()
      const saved = request
      await attach(
        new File([blob], decodeURIComponent(cached.headers.get('X-Name')!), { type: blob.type }),
      )
      request = saved
      refresh()
    }
    if (share && /^[a-f0-9-]{36}$/.test(share)) {
      const cache = await caches.open('sharing')
      const data = await (await cache.match('/share/' + share))?.formData()
      if (data) {
        text.value = [text.value, data.get('text') || data.get('title'), data.get('url')]
          .filter(Boolean)
          .join('\n')
        changed()
        const file = data.get('file')
        if (file instanceof File) await attach(file)
        await cache.delete('/share/' + share)
      }
    }
  }
  if (!text.value && navigator.onLine) {
    const draft = (await api('draft')).text
    if (draft && !text.value) {
      text.value = draft
      changed()
      await api('draft', { text: draft, allow: true })
    }
  }
}
