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

export function hasDraft(session: string) {
  const entry = draft.session === session ? draft : parked.get(session)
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

export function discard(sent: Draft, session?: string) {
  const key = destination(sent)
  if (key && parked.get(key) === sent) parked.delete(key)
  if (draft === sent) draft = { text: '', session }
}

let cached: File | undefined
let saving = Promise.resolve()
export async function restoreFile() {
  if (!window.caches) return
  const owner = draft
  const response = await (await caches.open('draft')).match('/file')
  if (!response || response.headers.get('X-Chat') !== (destination(owner) || '')) return
  const blob = await response.blob()
  if (draft === owner && !owner.file)
    cached = draft.file = new File([blob], decodeURIComponent(response.headers.get('X-Name')!), { type: blob.type })
}

export function saveDraft() {
  const { text, session, route, request, file } = draft
  localStorage.draft = JSON.stringify({ text, session, route, request })
  if (!window.caches || cached === file) return
  cached = file
  const chat = destination() || ''
  saving = saving.then(async () => {
    const cache = await caches.open('draft')
    if (cached !== file) return
    if (file)
      await cache.put('/file', new Response(file, {
        headers: { 'Content-Type': file.type, 'X-Name': encodeURIComponent(file.name), 'X-Chat': chat },
      }))
    else await cache.delete('/file')
  }).catch(() => {
    if (file && cached === file) toast('Keep this tab open. The attachment could not be saved.')
  })
}
