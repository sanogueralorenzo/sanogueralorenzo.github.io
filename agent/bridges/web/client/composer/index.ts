import { ArrowUp, Mic, Phone, X } from 'lucide'
import { attachments, sharedDraft } from './attachments'
import { bindInput } from './input'
import { isActive, type Destinations, type Route, type Row, type Thread } from '../chats/types'
import { deliver, sharedFile, uncertainDelivery } from '../delivery'
import { api } from '../connection'
import type { Activity } from '../conversation/activity'
import { changeRoute, currentDraft, finishSend, hasDraft, switchDraft } from './drafts'
import { capture, endCall, type Mode } from '../voice'
import { $, button, icon, toast, dialog } from '../ui'

const text = $<HTMLTextAreaElement>('#compose textarea')
const composer = $<HTMLFormElement>('#composer')
export const call = button('Call', () => void voice('call'), Phone)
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
let draftChanged: (voiceChanged: boolean) => void
function refresh(voiceChanged = false) {
  const { message, sending, recording, failure: error } = currentDraft()
  failure.hidden = !error || !!recording
  if (error) $('#send-failure span').textContent = error
  send.hidden = !!recording || (!message.text.trim() && !message.files?.length)
  mic.classList.toggle('primary', send.hidden)
  send.disabled = !!sending
  draftChanged(voiceChanged)
}
function changed() {
  currentDraft().edit({ text: text.value })
  refresh()
}
function openDraft(target: { session?: string; route?: Route }) {
  endCall()
  if (currentDraft().recording) return
  switchDraft(target)
  showDraft()
  targetChanged()
}
function showDraft() {
  text.value = currentDraft().message.text
  files.renderFiles()
  refresh()
}
export async function confirmReply(session: string, activity: Activity | undefined, connected: boolean) {
  const owner = currentDraft()
  const sent = owner.message
  if (!sent.request || sent.session !== session) return
  if (!activity?.queue?.some(item => item.request === sent.request)) {
    if (!connected || owner.busy) return
    const receipt = await api('receipt', { request: sent.request }).catch(() => undefined)
    if (receipt?.id !== sent.request || owner.message !== sent || owner.busy) return
  }
  if (finishSend(owner, session, sent)) showDraft()
}
let dictationProvider: string | undefined
export function followChat(row?: Row, fallback?: Thread, destinations?: Destinations) {
  const draft = currentDraft().message
  const provider = draft.route?.provider ?? (draft.session ?? row?.session)?.split(':', 1)[0] ?? destinations?.provider
  dictationProvider = provider && destinations?.dictation.includes(provider) ? provider : undefined
  call.hidden = !provider?.startsWith('codex')
  call.disabled = !!row && isActive(row)
  call.title = call.disabled ? 'Call when this turn finishes' : 'Start voice call'
  const title = (row ?? fallback)?.title
  const action = row?.canStop && row.codex ? 'Queue in' : 'Reply to'
  text.ariaLabel = title ? action + ' ' + title : 'Message Agent'
  if (row && !draft.session && !draft.route) {
    if (!currentDraft().busy && !currentDraft().hasContent && hasDraft(row.session)) {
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
  if (currentDraft().busy || $('#compose').hidden) return false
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
  if (currentDraft().recording) return
  changeRoute(route)
  showDraft()
  targetChanged()
  text.focus({ preventScroll: true })
}
async function submit() {
  if (currentDraft().recording) return mic.click()
  await sendMessage()
}
async function sendMessage() {
  const owner = currentDraft()
  const sent = owner.beginSend()
  if (!sent) return
  const { text: prompt, files, route, session, direct, request } = sent
  const fields = { text: prompt.trim(), route, session, direct }
  try {
    refresh()
    const shared = files?.length ? await Promise.all(files.map(sharedFile)) : undefined
    const result = await deliver({ ...fields, shared }, request)
    if (owner.sending !== request) return
    if (result.goal) toast(result.goal.objective + ' · ' + result.goal.status)
    if (owner.message.request !== request && result.route) return
    const visible = finishSend(owner, result.session || session, sent)
    if (!visible) return
    if (result.route) {
      owner.recording = false
      return newChat(result.route)
    }
    showDraft()
    targetChanged(!!result.session && result.session !== session)
  } catch (e) {
    if (owner.sending !== request) return
    if (owner.message.request !== request) return toast(e)
    const uncertain = uncertainDelivery(e)
    const reason = e instanceof Error && e.message || 'Couldn’t send.'
    owner.fail(uncertain ? 'Delivery unconfirmed.' : reason, uncertain)
    if (owner === currentDraft()) text.value = owner.message.text
  } finally {
    if (owner.sending === request) {
      owner.sending = undefined
      if (owner === currentDraft()) refresh()
    }
  }
}
export function dictateTo(session: string) {
  if (document.querySelector(':modal') || !replyTo(session, { focus: false })) return
  return voice('dictate', true)
}
async function voice(mode: Mode, direct = false) {
  const owner = currentDraft()
  if (owner.busy) return
  dialog.close()
  function recordingChanged(active: boolean) {
    owner.recording = active
    refresh(true)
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
      if (file) return files.attach([file], owner)
    } else {
      if (!dictationProvider) return toast('Set defaultVoice to a Codex command in config.json to use dictation.')
      await capture({
        mode,
        mic,
        provider: dictationProvider,
        async onTranscript(transcript) {
          owner.edit({ text: [transcript, owner.message.text.trim()].filter(Boolean).join('\n'), direct })
          if (owner !== currentDraft()) return toast('Dictation saved in the original chat.')
          await sendMessage()
        },
      }, recordingChanged)
    }
  } catch (error) {
    toast(error)
  }
}
export async function initComposer(share: string | null, onTarget: (select?: boolean) => void, onDraft: (voiceChanged: boolean) => void) {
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
    if (shared.file instanceof File) files.attach([shared.file], owner)
  }
}
