import { ArrowUp, Mic, Phone, X } from 'lucide'
import { attachments, sharedDraft } from './attachments'
import { bindInput } from './input'
import { isActive, type Route, type Row, type Thread } from '../chats/types'
import { deliver, sharedFile, uncertainDelivery } from '../delivery'
import { changeRoute, currentDraft, finishSend, hasDraft, switchDraft } from './drafts'
import { capture, endCall, type Mode } from '../voice'
import { $, button, icon, toast, dialog } from '../ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
export const call = button('Start voice call', () => void voice('call'), Phone)
call.append('Call')
const mic = $<HTMLButtonElement>('#mic'),
  send = $<HTMLButtonElement>('#send')
const files = attachments(refresh)
export const attachmentBar = files.bar(() => voice('attach'))
const failure = $('#send-failure')
failure.append(button('Retry', submit), button('Dismiss error', () => {
  currentDraft().failure = undefined
  failure.hidden = true
}, X))
let targetChanged: (select?: boolean) => void
let draftChanged: () => void
function refresh() {
  const { message, sending, failure: error } = currentDraft()
  failure.hidden = !error
  if (error) $('#send-failure span').textContent = error
  send.hidden = !message.text.trim() && !message.file
  mic.hidden = !send.hidden
  send.disabled = !!sending
  draftChanged()
}
function changed() {
  currentDraft().edit({ text: text.value })
  refresh()
}
function openDraft(target: { session?: string; route?: Route }) {
  endCall()
  switchDraft(target)
  showDraft()
  targetChanged()
}
function showDraft() {
  text.value = currentDraft().message.text
  files.renderFile()
  refresh()
}
export function followChat(row?: Row, fallback?: Thread, defaultProvider?: string) {
  const draft = currentDraft().message
  const provider = draft.route?.provider ?? draft.session ?? row?.session ?? defaultProvider
  call.hidden = !provider?.startsWith('codex')
  call.disabled = !!row && isActive(row)
  call.title = call.disabled ? 'Call when this turn finishes' : 'Start voice call'
  const title = (row ?? fallback)?.title
  const action = row?.canStop && row.codex ? 'Queue in' : 'Reply to'
  text.ariaLabel = title ? action + ' ' + title : 'Message Agent'
  text.placeholder = title ? text.ariaLabel + '…' : 'Message…'
  if (row && !draft.session && !draft.route) {
    if (!currentDraft().hasContent && hasDraft(row.session)) {
      switchDraft({ session: row.session })
      showDraft()
    } else {
      currentDraft().bindSession(row.session)
    }
  }
}
export function allChats() {
  openDraft({})
}
export function replyTo(session: string, { clearText = false, select = true, focus = matchMedia('(pointer: fine)').matches } = {}) {
  if (currentDraft().sending || $('#compose').hidden) return false
  if (clearText) currentDraft().edit({ text: '' })
  switchDraft({ session })
  showDraft()
  targetChanged(select)
  if (focus) text.focus({ preventScroll: true })
  return true
}
export function newChat(route: Route) {
  openDraft({ route })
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
  const sent = owner.beginSend()
  if (!sent) return
  const { text: prompt, file, route, session, request } = sent
  const fields = { text: prompt.trim(), route, session }
  try {
    refresh()
    const shared = file ? await sharedFile(file) : undefined
    const result = await deliver({ ...fields, shared }, request, file ? undefined : AbortSignal.timeout(10000))
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    if (owner.message.request !== request && result.route) return
    const visible = finishSend(owner, result.session || session, sent)
    if (!visible) return
    if (result.route) return newChat(result.route)
    showDraft()
    targetChanged(!!result.session && result.session !== session)
  } catch (e) {
    if (owner.message.request !== request) return toast(e)
    const uncertain = uncertainDelivery(e)
    const reason = e instanceof Error && e.message || 'Couldn’t send.'
    owner.fail(uncertain ? 'Delivery unconfirmed.' : reason, uncertain)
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
  function recordingChanged(active: boolean) {
    owner.recording = active
    if (owner === currentDraft()) draftChanged()
  }
  try {
    if (mode === 'call') {
      await capture({
        mode,
        session: owner.message.session,
        route: owner.message.route,
        onStart(session) {
          owner.bindSession(session)
          targetChanged(true)
        },
      }, recordingChanged)
    } else if (mode === 'attach') {
      const file = await capture({ mode }, recordingChanged)
      if (file) return files.attach(file, owner)
    } else {
      await capture({
        mode,
        async onTranscript(transcript, send) {
          owner.edit({ text: [owner.message.text.trimEnd(), transcript].filter(Boolean).join(' ') })
          if (currentDraft() !== owner) return toast('Dictation saved in the original chat.')
          text.value = owner.message.text
          refresh()
          if (send) await submit()
        },
      }, recordingChanged)
    }
  } catch (error) {
    toast(error)
  }
}
export async function initComposer(share: string | null, onTarget: (select?: boolean) => void, onDraft: () => void) {
  targetChanged = onTarget
  draftChanged = onDraft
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
  const shared = await sharedDraft(share)
  if (shared && owner === currentDraft()) {
    text.value = [text.value, shared.text, shared.url].filter(Boolean).join('\n')
    changed()
    if (shared.file instanceof File) files.attach(shared.file, owner)
  }
}
