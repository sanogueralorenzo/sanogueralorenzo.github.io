import {
  ArrowLeft,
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
import { api, type Route, type Row } from './connection'
import { draft, discard, restoreDraft, restoreFile, saveDraft, switchDraft, type Draft } from './drafts'
import { capture, endCall, type Mode, voiceTarget } from './voice'
import { $, button, el, icon, toast, dialog, sheet, previewText } from './ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
const compose = $('#compose')
const fileBox = $('#file'),
  target = $('#target'),
  send = $<HTMLButtonElement>('#send')
let targetChanged: (row?: Row) => void
let preview = ''
export function newChatRoute() {
  return draft.route
}
export function replyTarget() {
  return voiceTarget() || draft.session
}
function layout() {
  const compact = !draft.route && !compose.hidden && !text.value && !draft.file && target.hidden && document.activeElement !== text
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
  send.hidden = !text.value.trim() && !draft.file
  send.disabled = !!draft.sending
  layout()
  saveDraft()
}
function currentSession() {
  return $('#current').dataset.session
}
function changed() {
  draft.request = undefined
  draft.text = text.value
  if (!draft.route) draft.session ??= currentSession()
  refresh()
}
let origin: string | undefined
function cancelTarget() {
  if (draft.route) {
    switchDraft({ text: '', session: origin })
    showDraft()
    targetChanged()
  } else {
    draft.reply = undefined
    renderTarget()
    changed()
  }
}
function renderTarget() {
  $('#home').hidden = !!draft.route
  $('#cancel-new').hidden = !draft.route
  const { reply } = draft
  target.hidden = !reply
  if (!reply) return target.replaceChildren()
  target.replaceChildren(
    createElement(Reply),
    el('span', '', 'Reply · ' + reply.text),
    button('Cancel reply', cancelTarget, X),
  )
}
function showDraft() {
  text.value = draft.text
  renderTarget()
  renderFile()
  refresh()
}
export function followChat(row?: Row) {
  text.placeholder = row?.canStop && row.codex ? 'Queue a follow-up…' : 'Message Agent…'
  if (!row || draft.session || draft.route) return
  if (draft.text || draft.file) {
    draft.session = row.session
    saveDraft()
  } else if (restoreDraft(row.session)) showDraft()
}
export function selectChat(row: Row) {
  endCall()
  switchDraft({ session: row.session, text: '' })
  showDraft()
  targetChanged(row)
}
export function newChat(route: Route) {
  endCall()
  if (!draft.route) origin = currentSession()
  switchDraft({ route, text: '' })
  showDraft()
  targetChanged()
  write()
}
export function respond(row: Row, user = false) {
  endCall()
  if (draft.session !== row.session) switchDraft({ session: row.session, text: '' })
  draft.reply = { id: row.id, text: previewText(user ? row.text : row.answer), user }
  draft.request = undefined
  showDraft()
  targetChanged()
  write()
}
async function encode(file: File) {
  const reader = new FileReader()
  return await new Promise<string>((resolve, reject) => {
    reader.onload = () => resolve(String(reader.result).split(',')[1])
    reader.onerror = () => reject(Error('Could not read the file.'))
    reader.readAsDataURL(file)
  })
}
async function attach(file?: File, owner: Draft = draft) {
  if (file) {
    const limit = /^(video|audio)\//.test(file.type) ? 24 : 6
    if (!file.size || file.size > limit * 1024 * 1024)
      throw Error('Choose a nonempty file up to ' + limit + ' MB.')
  }
  owner.file = file
  owner.request = undefined
  if (draft !== owner) return
  renderFile()
  changed()
}
function renderFile() {
  const file = draft.file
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
  if (draft.sending || (!draft.text.trim() && !draft.file)) return
  const owner = draft
  owner.sending = true
  owner.request ??= crypto.randomUUID()
  refresh()
  const { text: prompt, file, route, reply, session, request } = owner
  const fields = {
    text: prompt.trim(),
    route,
    key: reply?.id,
    session: reply || route ? undefined : session || currentSession(),
    replyToUser: reply?.user,
  }
  try {
    const shared = file
      ? { name: file.name, type: file.type || 'text/plain', data: await encode(file) }
      : undefined
    const result = await deliver('send', { ...fields, shared }, request)
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    if (owner.request !== request) return
    const visible = draft === owner
    discard(owner, result.session || session)
    if (!visible) return
    if (result.route) return newChat(result.route)
    text.blur()
    showDraft()
    targetChanged()
  } catch (e) {
    toast(e)
    if (
      !(e instanceof TypeError) &&
      !(e instanceof DOMException) &&
      !(e instanceof Error && e.message.startsWith('Delivery unconfirmed'))
    )
      owner.request = undefined
  } finally {
    owner.sending = false
    refresh()
  }
}
function picker(label: string, accept: string, kind: typeof Camera, capture = false) {
  const owner = draft
  const input = el('input')
  input.type = 'file'
  input.accept = accept
  if (capture) input.setAttribute('capture', 'environment')
  input.onchange = () => {
    if (input.files?.[0]) attach(input.files[0], owner).catch(toast)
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
  if (draft.sending) return
  dialog.close()
  const owner = draft
  const session = owner.session || currentSession()
  if (mode !== 'call') {
    if (!owner.route) owner.session = session
    owner.recording = true
  }
  try {
    const result = await capture(mode, session, layout)
    if (!result) return
    if (result instanceof File) return await attach(result, owner)
    owner.text = [owner.text.trimEnd(), result.text].filter(Boolean).join(' ')
    owner.request = undefined
    if (draft !== owner) return toast('Dictation saved in the original chat.')
    text.value = owner.text
    changed()
    if (result.send) await submit()
  } catch (error) {
    toast(error)
  } finally {
    owner.recording = false
  }
}
export async function initComposer(share: string | null, onTarget: (row?: Row) => void) {
  targetChanged = onTarget
  icon($('#cancel-new'), 'Cancel new chat', ArrowLeft)
  $('#cancel-new').onclick = cancelTarget
  icon($('#attach'), 'Add attachment', Plus)
  icon($('#keyboard'), 'Type a message', Keyboard)
  icon($('#voice'), 'Start voice call', Phone)
  $('#voice').onclick = () => voice('call')
  icon($('#mic'), 'Dictate', Mic)
  icon(send, 'Send', ArrowUp)
  showDraft()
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
  document.addEventListener('mousedown', (e) => {
    if (document.activeElement === text && e.target instanceof Element && e.target.closest('main button, main [role=button], #compose button'))
      e.preventDefault()
  })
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
      if (viewport.height > height + 100 && !text.value && !draft.file && !draft.reply) text.blur()
      height = viewport.height
    })
  }
  text.onkeydown = (e) => {
    if (e.key === 'Escape') {
      if (draft.reply || draft.route) cancelTarget()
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
    await restoreFile()
    if (draft.file) showDraft()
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
    const imported = (await api('draft')).text
    if (imported && !text.value) {
      text.value = imported
      changed()
      await api('draft', { text: imported, allow: true })
    }
  }
}
