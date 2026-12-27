import { toast } from '../ui'
import type { Route } from '../connection'

type Draft = {
  text: string
  session?: string
  route?: Route
  origin?: string
  file?: File
  request?: string
  sending?: boolean
  recording?: boolean
}

const parked = new Map<string, Draft>()
let draft: Draft = JSON.parse(localStorage.draft || '{"text":""}')

export function currentDraft() {
  return draft
}

function destination({ route, session }: Draft = draft) {
  return route ? `new:${route.provider}/${route.project}` : session
}

function unsent(d: Draft) {
  return !!(d.text || d.file || d.recording || d.sending)
}

export function switchDraft(next: Draft) {
  const from = destination()
  const to = destination(next)
  if (from && unsent(draft)) parked.set(from, draft)
  draft = (to && parked.get(to)) || next
  if (next.route) draft.origin = next.origin
  if (to) parked.delete(to)
}

function draftFor(session: string) {
  return draft.session === session ? draft : parked.get(session)
}

export function hasDraft(session: string) {
  const entry = draftFor(session)
  return !!(entry?.text || entry?.file)
}

export function hasParkedDrafts() {
  return [...parked.values()].some(unsent)
}

export function hasUnsentDrafts() {
  return unsent(draft) || hasParkedDrafts()
}

export function restoreDraft(session: string) {
  if (!parked.has(session)) return false
  switchDraft({ session, text: '' })
  return true
}

export function finishSend(owner: Draft, session: string | undefined, sent: Pick<Draft, 'text' | 'file'>) {
  const key = destination(owner)
  if (owner.text === sent.text) owner.text = ''
  if (owner.file === sent.file) owner.file = undefined
  owner.request = undefined
  owner.sending = false
  const existing = session && session !== key ? draftFor(session) : undefined
  const occupied = existing && unsent(existing)
  const followUp = unsent(owner)
  if (occupied && followUp) return draft === owner
  if (key && parked.get(key) === owner) parked.delete(key)
  owner.route = undefined
  owner.origin = undefined
  owner.session = session
  if (draft === owner || (draft === existing && !occupied)) {
    draft = occupied ? existing : owner
    if (session) parked.delete(session)
    return true
  }
  if (session && followUp) parked.set(session, owner)
  return false
}

let cached: { file: File; chat: string } | undefined
let saving = Promise.resolve()
export async function restoreFile() {
  if (!window.caches) return
  const owner = draft
  const response = await (await caches.open('draft')).match('/file')
  if (!response || response.headers.get('X-Chat') !== (destination(owner) || '')) return
  const blob = await response.blob()
  if (draft === owner && !owner.file) {
    owner.file = new File([blob], decodeURIComponent(response.headers.get('X-Name')!), { type: blob.type })
    cached = { file: owner.file, chat: destination(owner) || '' }
  }
}

export function saveDraft() {
  const { text, session, route, request, file } = draft
  localStorage.draft = JSON.stringify({ text, session, route, request })
  const pending = file && { file, chat: destination() || '' }
  if (!window.caches || (cached?.file === file && cached?.chat === pending?.chat)) return
  cached = pending
  saving = saving.then(async () => {
    const cache = await caches.open('draft')
    if (cached !== pending) return
    if (!pending) {
      await cache.delete('/file')
      return
    }
    const { file, chat } = pending
    await cache.put('/file', new Response(file, {
      headers: { 'Content-Type': file.type, 'X-Name': encodeURIComponent(file.name), 'X-Chat': chat },
    }))
  }).catch(() => {
    if (file && cached === pending) toast('Keep this tab open. The attachment could not be saved.')
  })
}
