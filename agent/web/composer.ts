import {
  ArrowUp,
  AudioLines,
  Camera,
  FileText,
  Images,
  Mic,
  Phone,
  X,
} from 'lucide'
import { api, type Route, type Row } from './connection'
import { deliver, sharedFile } from './delivery'
import { draft, discard, restoreDraft, restoreFile, saveDraft, switchDraft, type Draft } from './drafts'
import { capture, endCall, type Mode, voiceTarget } from './voice'
import { $, button, el, icon, toast, dialog } from './ui'

const touch = matchMedia('(pointer: coarse)')
const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
export const cancel = $('#cancel-new')
export const call = $<HTMLButtonElement>('#voice')
const fileBox = $('#file'),
  mic = $<HTMLButtonElement>('#mic'),
  send = $<HTMLButtonElement>('#send')
let targetChanged: (row?: Row) => void
let preview = ''
export function newChatRoute() {
  return draft.route
}
export function selectedSession() {
  return voiceTarget() || draft.session
}
function resizeInput() {
  text.style.height = 'auto'
  if (text.value) text.style.height = text.scrollHeight + 'px'
}
function refresh() {
  send.hidden = !text.value.trim() && !draft.file
  mic.hidden = !send.hidden
  send.disabled = !!draft.sending
  resizeInput()
  saveDraft()
}
function currentSession() {
  return $('#current').dataset.session
}
function canCompose() {
  return !dialog.open && !document.querySelector(':popover-open') && !$('#compose').hidden
}

function focusOnTyping(event: KeyboardEvent) {
  if (event.defaultPrevented || event.isComposing || event.key === ' ') return
  const paste = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'v'
  if (!paste && (event.metaKey || event.ctrlKey || event.altKey) && !event.getModifierState('AltGraph')) return
  if (event.key.length !== 1 && event.key !== 'Dead') return
  if (event.target instanceof Element && event.target.closest('input, textarea, select, [contenteditable], audio, video')) return
  if (canCompose()) text.focus({ preventScroll: true })
}

function changed() {
  draft.request = undefined
  draft.text = text.value
  if (!draft.route) draft.session ??= currentSession()
  refresh()
}
let origin: string | undefined
function cancelNewChat() {
  switchDraft({ text: '', session: origin })
  showDraft()
  targetChanged()
}
function showDraft() {
  text.value = draft.text
  cancel.hidden = !draft.route
  renderFile()
  refresh()
}
export function followChat(row?: Row) {
  call.hidden = !!draft.route || row?.codex === false
  call.disabled = row?.state === 'working' || row?.state === 'reconnecting'
  call.title = call.disabled ? 'Call when this turn finishes' : 'Start voice call'
  text.placeholder = row?.canStop && row.codex ? 'Queue reply…' : 'Message…'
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
  text.focus({ preventScroll: true })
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

async function submit() {
  if (draft.sending || (!draft.text.trim() && !draft.file)) return
  const owner = draft
  owner.sending = true
  owner.request ??= crypto.randomUUID()
  refresh()
  const { text: prompt, file, route, session, request } = owner
  const fields = {
    text: prompt.trim(),
    route,
    session: route ? undefined : session || currentSession(),
  }
  try {
    const shared = file ? await sharedFile(file) : undefined
    const result = await deliver('send', { ...fields, shared }, request)
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    if (owner.request !== request) return
    const visible = draft === owner
    discard(owner, result.session || session)
    if (!visible) return
    if (result.route) return newChat(result.route)
    if (touch.matches) text.blur()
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
  return button(label, () => {
    const owner = draft
    const input = el('input')
    input.type = 'file'
    input.accept = accept
    if (capture) input.setAttribute('capture', 'environment')
    input.onchange = () => {
      if (input.files?.[0]) attach(input.files[0], owner).catch(toast)
    }
    dialog.close()
    input.click()
  }, kind)
}

declare function showOpenFilePicker(): Promise<FileSystemFileHandle[]>

function filesButton() {
  if (!touch.matches || typeof showOpenFilePicker !== 'function')
    return picker('Files', 'image/*,video/*,audio/*,text/*,.pdf,.docx,.md,.json', FileText)
  return button('Files', async () => {
    const owner = draft
    dialog.close()
    try {
      const [handle] = await showOpenFilePicker()
      await attach(await handle.getFile(), owner)
    } catch (error) {
      if (!(error instanceof DOMException && error.name === 'AbortError')) throw error
    }
  }, FileText)
}

export function attachmentBar() {
  const bar = el('div', 'attachments')
  bar.setAttribute('role', 'group')
  bar.setAttribute('aria-label', 'Attachments')
  if (navigator.maxTouchPoints) bar.append(picker('Camera', 'image/*', Camera, true))
  bar.append(
    picker('Gallery', 'image/*,video/*', Images),
    filesButton(),
    button('Record audio', () => voice('attach'), AudioLines),
  )
  return bar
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
    const result = await capture(mode, session)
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
  cancel.onclick = cancelNewChat
  icon(call, 'Start voice call', Phone)
  call.append(el('span', '', 'Call'))
  call.onclick = () => voice('call')
  icon(mic, 'Dictate', Mic)
  icon(send, 'Send', ArrowUp)
  showDraft()
  mic.onclick = () => voice('dictate')
  composer.onsubmit = (e) => {
    e.preventDefault()
    void submit()
  }
  text.oninput = changed
  document.addEventListener('keydown', focusOnTyping)
  dialog.addEventListener('click', () => {
    if (text.value && !touch.matches && canCompose()) text.focus({ preventScroll: true })
  })
  document.addEventListener('mousedown', (e) => {
    if (document.activeElement === text && e.target instanceof Element && e.target.closest('main button, main [role=button], #compose button'))
      e.preventDefault()
  })
  let width = 0
  new ResizeObserver(([entry]) => {
    if (entry.contentRect.width === width) return
    width = entry.contentRect.width
    if (width && text.value) resizeInput()
  }).observe(text)
  text.onkeydown = (e) => {
    if (e.key === 'Escape') {
      if (draft.route) cancelNewChat()
      text.blur()
    }
    if (
      e.key === 'Enter' &&
      !e.isComposing &&
      !e.shiftKey &&
      (e.ctrlKey || e.metaKey || !touch.matches)
    ) {
      e.preventDefault()
      void submit()
    }
  }
  document.addEventListener('paste', (e) => {
    if (!canCompose()) return
    const file = e.clipboardData?.files[0]
    if (file) {
      e.preventDefault()
      attach(file).catch(toast)
    }
  })
  document.addEventListener('dragover', (e) => e.preventDefault())
  document.addEventListener('drop', (e) => {
    e.preventDefault()
    if (canCompose() && e.dataTransfer?.files[0]) attach(e.dataTransfer.files[0]).catch(toast)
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
