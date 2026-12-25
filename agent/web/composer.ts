import {
  ArrowUp,
  AudioLines,
  Camera,
  createElement,
  FileText,
  Images,
  Mic,
  Plus,
  Reply,
  Square,
  Video,
  X,
} from 'lucide'
import { api, type Row } from './connection'
import { $, button, el, icon, toast, dialog, sheet, previewText, threadLabel } from './ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
const fileBox = $('#file'),
  target = $('#target'),
  send = $<HTMLButtonElement>('#send')
const draft = JSON.parse(localStorage.draft || '{}')
let reply: { id?: string; session: string; text?: string; user?: boolean } | undefined = draft.reply
let request: string | undefined = draft.request
let anchor: string | undefined = draft.session
let targetChanged: (row?: Row) => void
export function replyTarget() {
  return reply?.session || anchor
}
let attachment: File | undefined
let submitting = false
let preview = ''
let recorder: MediaRecorder | undefined
let disposition = 'cancel'
text.value = draft.text || ''
function refresh() {
  text.style.height = 'auto'
  text.style.height = text.scrollHeight + 'px'
  send.hidden = !text.value.trim() && !attachment
  send.disabled = submitting
  localStorage.draft = JSON.stringify({ text: text.value, reply, request, session: anchor })
}
function currentSession() {
  return $('#current').dataset.session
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
  targetChanged()
  changed()
}
export function renderTarget(row?: Row) {
  target.hidden = !reply
  if (!reply) return
  if (reply.id) {
    target.replaceChildren(createElement(Reply), el('span', '', 'Reply · ' + reply.text))
  } else if (row) {
    target.replaceChildren(...threadLabel(row.session, row))
  } else {
    target.textContent = 'Loading chat…'
  }
  target.append(button('Cancel reply', clearTarget, X))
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
  targetChanged(row)
  changed()
  text.focus()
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
    text: text.value.trim() || 'Review this attachment.',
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
async function record(dictate: boolean) {
  dialog.close()
  if (!navigator.mediaDevices?.getUserMedia || !window.MediaRecorder)
    throw Error('Recording requires HTTPS and microphone access.')
  const destination = replyTarget() || currentSession()
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
  const bar = $('#record'),
    compose = $('#compose')
  let timer = 0
  const reset = () => {
    clearInterval(timer)
    stream.getTracks().forEach((t) => t.stop())
    recorder = undefined
    compose.hidden = false
    bar.hidden = true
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
    const meter = el('span')
    const start = Date.now()
    function tick() {
      const seconds = Math.floor((Date.now() - start) / 1000)
      meter.textContent =
        (dictate ? 'Dictating' : 'Recording') +
        ' · ' +
        Math.floor(seconds / 60) +
        ':' +
        String(seconds % 60).padStart(2, '0')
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
        bar.hidden = false
        bar.replaceChildren(el('span', '', 'Transcribing…'))
        const res = await api('dictate', blob)
        if (!res.text?.trim()) throw Error('No speech detected.')
        text.value = [text.value.trimEnd(), res.text.trim()].filter(Boolean).join(' ')
        changed()
        if (action === 'send') {
          if (destination === replyTarget()) await submit()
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
    timer = window.setInterval(tick, 250)
    compose.hidden = true
    bar.hidden = false
  } catch (e) {
    reset()
    throw e
  }
}
export async function initComposer(share: string | null, onTarget: (row?: Row) => void) {
  targetChanged = onTarget
  icon($('#attach'), 'Add attachment', Plus)
  icon($('#mic'), 'Dictate', Mic)
  icon(send, 'Send', ArrowUp)
  renderTarget()
  refresh()
  $('#mic').onclick = () => record(true).catch(toast)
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
  text.onkeydown = (e) => {
    if (e.key === 'Escape') clearTarget()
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
    if (document.hidden && recorder?.state === 'recording') {
      disposition = 'cancel'
      recorder.stop()
    }
  })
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
