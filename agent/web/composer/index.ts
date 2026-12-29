import { ArrowUp, Mic, Paperclip, Phone } from 'lucide'
import { attachments, sharedDraft } from './attachments'
import { bindInput } from './input'
import { api } from '../connection'
import type { Route, Row, Thread } from '../chats/types'
import { projectLabel } from '../chats/labels'
import { deliver, sharedFile } from '../delivery'
import { bindSession, changeRoute, currentDraft, finishSend, inTimeline, restoreFile, saveDraft, switchDraft } from './drafts'
import { capture, endCall, type Mode } from '../voice'
import { $, button, icon, toast, dialog } from '../ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
export const call = button('Start voice call', () => void voice('call'), Phone)
call.append('Call')
const mic = $<HTMLButtonElement>('#mic'),
  send = $<HTMLButtonElement>('#send')
const files = attachments(changed)
let targetChanged: () => void
let draftChanged: () => void
export function newChatRoute() {
  return currentDraft().route
}
export function selectedSession() {
  return currentDraft().session
}
function refresh() {
  const draft = currentDraft()
  send.hidden = !draft.text.trim() && !draft.file
  mic.hidden = !send.hidden
  send.disabled = !!draft.sending
  saveDraft()
  draftChanged()
}
function changed() {
  const draft = currentDraft()
  draft.request = undefined
  draft.text = text.value
  refresh()
}
function openDraft(target?: Route) {
  endCall()
  switchDraft(target)
  showDraft()
  targetChanged()
}
function showDraft() {
  const draft = currentDraft()
  text.value = draft.text
  files.renderFile()
  refresh()
}
export function followChat(row?: Row, fallback?: Thread) {
  const draft = currentDraft()
  call.hidden = draft.route ? !draft.route.provider.startsWith('codex') : row?.codex === false
  call.disabled = row?.state === 'working' || row?.state === 'reconnecting'
  call.title = call.disabled ? 'Call when this turn finishes' : 'Start voice call'
  const chat = row ?? fallback
  const project = chat?.project ?? draft.route?.project
  const destination = [project && projectLabel(project), chat?.title].filter(Boolean).join(' · ')
  const action = row?.canStop && row.codex ? 'Queue in' : 'Message'
  const label = destination ? action + ' ' + destination : action
  text.placeholder = label + '…'
  text.ariaLabel = text.title = label
  if (row && !draft.session && !draft.route) {
    draft.session = row.session
    saveDraft()
  }
}
export function allChats() {
  openDraft()
}
export function replyTo(session: string, { clearText = false, focus = true } = {}) {
  if (currentDraft().sending || $('#compose').hidden) return
  if (!inTimeline()) {
    switchDraft()
    showDraft()
  }
  const draft = currentDraft()
  draft.session = session
  draft.request = undefined
  if (clearText) draft.text = text.value = ''
  refresh()
  targetChanged()
  if (focus) text.focus({ preventScroll: true })
}
export function newChat(route: Route) {
  openDraft(route)
  text.focus({ preventScroll: true })
}
export function changeProject(route: Route) {
  changeRoute(route)
  showDraft()
  targetChanged()
  text.focus({ preventScroll: true })
}
async function submit() {
  const owner = currentDraft()
  if (owner.sending || (!owner.text.trim() && !owner.file)) return
  owner.request ??= crypto.randomUUID()
  owner.sending = owner.request
  refresh()
  const { text: prompt, file, route, session, request } = owner
  const fields = { text: prompt.trim(), route, session }
  try {
    const shared = file ? await sharedFile(file) : undefined
    const result = await deliver({ ...fields, shared }, request)
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    if (owner.request !== request && result.route) return
    const visible = finishSend(owner, result.session || session, { text: prompt, file })
    if (!visible) return
    if (result.route) return newChat(result.route)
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
    if (owner.sending) {
      owner.sending = undefined
      if (owner === currentDraft()) refresh()
    }
  }
}
async function voice(mode: Mode) {
  const owner = currentDraft()
  if (owner.sending) return
  dialog.close()
  owner.recording = true
  draftChanged()
  try {
    const result = await capture(mode, {
      session: owner.session,
      route: owner.route,
      onStart(session) {
        bindSession(owner, session)
        saveDraft()
        targetChanged()
      },
    })
    if (!result) return
    if (result instanceof File) return files.attach(result, owner)
    owner.text = [owner.text.trimEnd(), result.text].filter(Boolean).join(' ')
    owner.request = undefined
    if (currentDraft() !== owner) return toast('Dictation saved in the original chat.')
    text.value = owner.text
    refresh()
    if (result.send) await submit()
  } catch (error) {
    toast(error)
  } finally {
    owner.recording = false
    if (owner === currentDraft()) draftChanged()
  }
}
export async function initComposer(share: string | null, onTarget: () => void, onDraft: () => void) {
  targetChanged = onTarget
  draftChanged = onDraft
  icon($('#attach'), 'Attach', Paperclip)
  const tray = $('#attachment-actions')
  tray.append(files.bar(() => voice('attach')))
  tray.onclick = event => {
    if (event.target instanceof Element && event.target.closest('button')) tray.hidePopover()
  }
  icon(mic, 'Dictate', Mic)
  icon(send, 'Send', ArrowUp)
  showDraft()
  mic.onclick = () => voice('dictate')
  composer.onsubmit = (e) => {
    e.preventDefault()
    if (!$('#compose').hidden) void submit()
  }
  text.oninput = changed
  bindInput(text, submit, allChats, files.attach)
  const owner = currentDraft()
  owner.picking = true
  try {
    await restoreFile()
  } finally {
    owner.picking = false
    draftChanged()
  }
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
