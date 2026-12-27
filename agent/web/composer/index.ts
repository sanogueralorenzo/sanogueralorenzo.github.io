import { ArrowUp, Mic, Phone } from 'lucide'
import { attachments, sharedDraft } from './attachments'
import { bindInput, touch } from './input'
import { api, type Route, type Row } from '../connection'
import { deliver, sharedFile } from '../delivery'
import { currentDraft, finishSend, restoreDraft, restoreFile, saveDraft, switchDraft } from './drafts'
import { capture, endCall, type Mode } from '../voice'
import { $, el, icon, toast, dialog } from '../ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
export const cancel = $('#cancel-new')
export const call = $<HTMLButtonElement>('#voice')
const mic = $<HTMLButtonElement>('#mic'),
  send = $<HTMLButtonElement>('#send')
const files = attachments(changed)
let targetChanged: (row?: Row) => void
export function newChatRoute() {
  return currentDraft().route
}
export function selectedSession() {
  return currentDraft().session
}
function resizeInput() {
  text.style.height = 'auto'
  if (text.value) text.style.height = text.scrollHeight + 'px'
}
function refresh() {
  const draft = currentDraft()
  send.hidden = !text.value.trim() && !draft.file
  mic.hidden = !send.hidden
  send.disabled = !!draft.sending
  resizeInput()
  saveDraft()
}
function changed() {
  const draft = currentDraft()
  draft.request = undefined
  draft.text = text.value
  refresh()
}
function cancelNewChat() {
  switchDraft({ text: '', session: currentDraft().origin })
  showDraft()
  targetChanged()
}
function showDraft() {
  const draft = currentDraft()
  text.value = draft.text
  cancel.hidden = !draft.route
  files.renderFile()
  refresh()
}
export function followChat(row?: Row) {
  const draft = currentDraft()
  call.hidden = !!draft.route || row?.codex === false
  call.disabled = row?.state === 'working' || row?.state === 'reconnecting'
  call.title = call.disabled ? 'Call when this turn finishes' : 'Start voice call'
  text.placeholder = row?.canStop && row.codex ? 'Queue reply…' : 'Message…'
  if (!row || draft.session || draft.route) return
  if (!draft.text && !draft.file && restoreDraft(row.session)) return showDraft()
  draft.session = row.session
  if (draft.text || draft.file) saveDraft()
}
export function selectChat(row: Row) {
  endCall()
  switchDraft({ session: row.session, text: '' })
  showDraft()
  targetChanged(row)
}
export function newChat(route: Route) {
  endCall()
  const draft = currentDraft()
  const origin = draft.route ? draft.origin : draft.session
  switchDraft({ route, origin, text: '' })
  showDraft()
  targetChanged()
  text.focus({ preventScroll: true })
}
async function submit() {
  const owner = currentDraft()
  if (owner.sending || (!owner.text.trim() && !owner.file)) return
  owner.sending = true
  owner.request ??= crypto.randomUUID()
  refresh()
  const { text: prompt, file, route, session, request } = owner
  const fields = { text: prompt.trim(), route, session }
  try {
    const shared = file ? await sharedFile(file) : undefined
    const result = await deliver('send', { ...fields, shared }, request)
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    const edited = owner.request !== request
    if (edited && result.route) return
    const visible = finishSend(owner, result.session || session, { text: prompt, file })
    if (!visible) return
    if (result.route) return newChat(result.route)
    if (!edited && touch.matches) text.blur()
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
export function attachmentBar() {
  return files.bar(() => voice('attach'))
}

async function voice(mode: Mode) {
  const owner = currentDraft()
  if (owner.sending) return
  dialog.close()
  if (mode !== 'call') owner.recording = true
  try {
    const result = await capture(mode, owner.session)
    if (!result) return
    if (result instanceof File) return files.attach(result, owner)
    owner.text = [owner.text.trimEnd(), result.text].filter(Boolean).join(' ')
    owner.request = undefined
    if (currentDraft() !== owner) return toast('Dictation saved in the original chat.')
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
  bindInput(text, submit, cancelNewChat, files.attach)
  let width = 0
  new ResizeObserver(([entry]) => {
    if (entry.contentRect.width === width) return
    width = entry.contentRect.width
    if (width && text.value) resizeInput()
  }).observe(text)
  const owner = currentDraft()
  await restoreFile()
  if (owner !== currentDraft()) return
  if (owner.file) showDraft()
  const shared = await sharedDraft(share)
  if (shared && owner === currentDraft()) {
    text.value = [text.value, shared.text, shared.url].filter(Boolean).join('\n')
    changed()
    if (shared.file instanceof File && !files.attach(shared.file, owner)) return
    await shared.remove()
  }
  if (owner === currentDraft() && !text.value && navigator.onLine) {
    const imported = (await api('draft')).text
    if (imported && owner === currentDraft() && !text.value) {
      text.value = imported
      changed()
      await api('draft', { text: imported, allow: true })
    }
  }
}
