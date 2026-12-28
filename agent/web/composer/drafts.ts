import { toast } from '../ui'
import type { Route } from '../chats/types'

type Draft = {
  text: string
  session?: string
  route?: Route
  reply?: boolean
  picking?: boolean
  file?: File
  request?: string
  sending?: string
  recording?: boolean
}

const parked = new Map<string, Draft>()
let draft: Draft = JSON.parse(localStorage.draft || '{"text":""}')

export function currentDraft() {
  return draft
}

function routeKey(route: Route) {
  return `new:${route.provider}/${route.project}`
}

function destination({ route, session }: Draft) {
  return route ? routeKey(route) : session
}

export function inTimeline() {
  return !draft.route
}

function slot(route?: Route) {
  return route ? routeKey(route) : 'all'
}

export function locked(d = draft) {
  return !!(d.reply || unsent(d))
}

function unsent(d: Draft) {
  return !!(d.text || d.file || d.picking || d.recording || d.sending)
}

export function switchDraft(route?: Route) {
  if (unsent(draft)) parked.set(slot(draft.route), draft)
  const key = slot(route)
  draft = parked.get(key) ?? { route, text: '' }
  parked.delete(key)
}

export function bindSession(owner: Draft, session?: string) {
  owner.session = session
  owner.route = undefined
}

export function hasDraft(session: string) {
  const entry = draft.session === session ? draft : parked.get('all')
  return entry?.session === session && !!(entry.text || entry.file)
}

export function newDrafts() {
  return Array.from(parked.values()).flatMap(({ route, text, file }) => {
    const label = text.trim().slice(0, 100) || file?.name
    return route && label ? [{ route, label }] : []
  })
}

export function changeRoute(route: Route) {
  if (!draft.route || draft.sending) throw Error('Wait for the message to finish sending.')
  if (!unsent(draft)) return switchDraft(route)
  if (parked.has(routeKey(route)))
    throw Error('That destination already has a draft. Open it in Chats.')
  draft.route = route
  draft.request = undefined
}

export function hasParkedDrafts() {
  return [...parked.values()].some(unsent)
}

export function finishSend(owner: Draft, session: string | undefined, sent: Pick<Draft, 'text' | 'file'>) {
  const visible = owner === draft
  const key = slot(owner.route)
  if (owner.text === sent.text) owner.text = ''
  if (owner.file === sent.file) owner.file = undefined
  owner.request = undefined
  owner.sending = undefined
  if (!unsent(owner)) {
    owner.reply = false
    if (parked.get(key) === owner) parked.delete(key)
    if (visible && (owner.route || parked.has('all'))) switchDraft()
  } else if (owner.route && session) {
    if (parked.get(key) === owner) parked.delete(key)
    bindSession(owner, session)
    if (!visible) parked.set('all', owner)
  }
  owner.session ??= session
  return visible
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
  const { text, session, route, request, file, reply } = draft
  localStorage.draft = JSON.stringify({ text, session, route, request, reply })
  if (!window.caches) return
  const chat = destination(draft) || ''
  if (cached?.file === file && (!file || cached?.chat === chat)) return
  const pending = file && { file, chat }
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
