import {
  ArrowUp,
  AudioLines,
  Camera,
  createElement,
  FileText,
  Images,
  Keyboard,
  Mic,
  Plus,
  Reply,
  Square,
  Video,
  X,
} from 'lucide'
import { api, type Row } from './connection'
import { startVoice } from './voice'
import { waveform } from './waveform'
import { $, button, el, icon, toast, dialog, sheet, previewText } from './ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
const compose = $('#compose')
const mic = $<HTMLButtonElement>('#mic')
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
  return callTarget || reply?.session || anchor
}
let attachment: File | undefined
let submitting = false
let preview = ''
let call: AbortController | undefined
let callTarget: string | undefined
let recorder: MediaRecorder | undefined
let disposition = 'cancel'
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
  call?.abort()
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
function voice() {
  if (call || mic.disabled || recorder || submitting) return
  const key = destination()
  if (key && !key.startsWith('codex:') && !key.startsWith('codex-')) {
    toast('Select a Codex chat for live voice.')
    return
  }
  const controller = (call = new AbortController())
  callTarget = key
  compose.hidden = true
  const bar = $('#record')
  bar.hidden = false
  layout()
  controller.signal.onabort = () => {
    call = undefined
    callTarget = undefined
    bar.hidden = true
    bar.replaceChildren()
    compose.hidden = false
    layout()
  }
  startVoice(key, bar, controller).catch((error) => {
    if (!controller.signal.aborted) toast(error)
  }).finally(() => controller.abort())
}
async function record(dictate: boolean) {
  dialog.close()
  if (!navigator.mediaDevices?.getUserMedia || !window.MediaRecorder)
    throw Error('Recording requires HTTPS and microphone access.')
  const recordingTarget = destination()
  if (call || mic.disabled || recorder) return
  mic.disabled = true
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true }).finally(() => {
    mic.disabled = false
  })
  const bar = $('#record')
  let timer = 0
  let stopWaveform: (() => void) | undefined
  const reset = () => {
    clearInterval(timer)
    stopWaveform?.()
    stream.getTracks().forEach((t) => t.stop())
    recorder = undefined
    compose.hidden = false
    bar.hidden = true
    layout()
  }
  try {
    const type = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/ogg;codecs=opus'].find((t) =>
      MediaRecorder.isTypeSupported(t),
    )
    if (!type) throw Error('This browser cannot record a supported format.')
    const rec = (recorder = new MediaRecorder(stream, { mimeType: type }))
    const parts: Blob[] = []
    disposition = 'cancel'
    function stop(action: string) {
      if (rec.state === 'inactive') return
      disposition = action
      rec.stop()
    }
    const meter = el('time')
    const wave = el('canvas')
    wave.setAttribute('aria-hidden', 'true')
    const start = Date.now()
    function tick() {
      const seconds = Math.floor((Date.now() - start) / 1000)
      meter.textContent = Math.floor(seconds / 60) + ':' + String(seconds % 60).padStart(2, '0')
      if (seconds >= 120) stop('review')
    }
    rec.ondataavailable = (e) => parts.push(e.data)
    rec.onerror = () => {
      reset()
      toast('Recording interrupted.')
    }
    rec.onstop = async () => {
      const action = disposition
      const mime = type.split(';')[0]
      const blob = new Blob(parts, { type: mime })
      reset()
      if (action === 'cancel') return
      try {
        if (!dictate) {
          await attach(
            new File([blob], 'Recording.' + (mime === 'audio/mp4' ? 'm4a' : mime.slice(6)), {
              type: mime,
            }),
          )
          return
        }
        compose.hidden = true
        layout()
        bar.hidden = false
        bar.replaceChildren(el('span', '', 'Transcribing…'))
        const res = await api('dictate', blob)
        if (!res.text?.trim()) throw Error('No speech detected.')
        text.value = [text.value.trimEnd(), res.text.trim()].filter(Boolean).join(' ')
        changed()
        if (action === 'send') {
          if (recordingTarget === destination()) await submit()
          else toast('The chat changed. Review your dictation before sending.')
        }
      } catch (e) {
        toast(e)
      } finally {
        compose.hidden = false
        bar.hidden = true
        refresh()
      }
    }
    bar.replaceChildren(
      button('Cancel recording', () => stop('cancel'), X),
      wave,
      meter,
      button(dictate ? 'Review dictation' : 'Attach recording', () => stop('review'), Square),
    )
    if (dictate) {
      const arrow = button('Send dictation', () => stop('send'), ArrowUp)
      arrow.className = 'primary'
      bar.append(arrow)
    }
    rec.start()
    tick()
    timer = window.setInterval(tick, 1000)
    compose.hidden = true
    bar.hidden = false
    layout()
    stopWaveform = waveform(stream, wave)
  } catch (e) {
    reset()
    throw e
  }
}
export async function initComposer(share: string | null, onTarget: (row?: Row) => void) {
  targetChanged = onTarget
  icon($('#attach'), 'Add attachment', Plus)
  icon($('#keyboard'), 'Type a message', Keyboard)
  icon($('#voice'), 'Start voice call', Mic)
  $('#voice').onclick = voice
  icon(mic, 'Dictate', Mic)
  icon(send, 'Send', ArrowUp)
  renderTarget()
  refresh()
  $('#keyboard').onclick = write
  mic.onclick = () => record(true).catch(toast)
  $('#attach').onclick = () =>
    sheet(
      'Add attachment',
      picker('Photo', 'image/*', Camera, true),
      picker('Video', 'video/*', Video, true),
      picker('Gallery', 'image/*,video/*', Images),
      picker('Files', 'image/*,audio/*,video/*,text/*,.pdf,.docx,.md,.json', FileText),
      button('Record audio', () => record(false), AudioLines, true),
    )
  composer.onsubmit = (e) => {
    e.preventDefault()
    void submit()
  }
  text.oninput = changed
  text.onblur = layout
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
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) call?.abort()
    if (document.hidden && recorder?.state === 'recording') {
      disposition = 'cancel'
      recorder.stop()
    }
  })
  window.addEventListener('pagehide', () => call?.abort())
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
