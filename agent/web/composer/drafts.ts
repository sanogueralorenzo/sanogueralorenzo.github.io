import type { Route } from '../chats/types'

type Message = Readonly<{
  text: string
  session?: string
  route?: Route
  file?: File
  request?: string
}>

class Draft {
  constructor(public message: Message) {}
  picking?: boolean
  sending?: string
  recording?: boolean

  get hasContent() {
    return !!(this.message.text || this.message.file)
  }

  edit(changes: Partial<Omit<Message, 'request'>>) {
    this.message = { ...this.message, ...changes, request: undefined }
  }

  bindSession(session: string) {
    this.message = { ...this.message, session, route: undefined }
  }

  clearRequest() {
    this.message = { ...this.message, request: undefined }
  }

  beginSend() {
    const { text, file } = this.message
    if (this.sending || (!text.trim() && !file)) return
    const request = this.message.request ?? crypto.randomUUID()
    const sent = { ...this.message, request } as const
    this.message = sent
    this.sending = request
    return sent
  }
}

const parked = new Map<string, Draft>()
let draft = new Draft(JSON.parse(localStorage.draft || '{"text":""}'))

export function currentDraft() {
  return draft
}

function routeKey(route: Route) {
  return `new:${route.provider}/${route.project}`
}

export function destination({ route, session }: Message) {
  return route ? routeKey(route) : session ?? ''
}

export function selectedSession() {
  return draft.message.session
}

export function inTimeline() {
  return !draft.message.route
}

function slot(route?: Route) {
  return route ? routeKey(route) : 'all'
}

function unsent(d: Draft) {
  return !!(d.hasContent || d.picking || d.recording || d.sending)
}

export function switchDraft(route?: Route) {
  if ((route && draft.message.session) || unsent(draft)) parked.set(slot(draft.message.route), draft)
  const key = slot(route)
  draft = parked.get(key) ?? new Draft({ route, text: '' })
  parked.delete(key)
}

export function hasDraft(session: string) {
  const entry = selectedSession() === session ? draft : parked.get('all')
  return entry?.message.session === session && unsent(entry)
}

export function newDrafts() {
  return Array.from(parked.values()).flatMap(({ message: { route, text, file } }) => {
    const label = text.trim().slice(0, 100) || file?.name
    return route && label ? [{ route, label }] : []
  })
}

export function changeRoute(route: Route) {
  if (!draft.message.route || draft.sending) throw Error('Wait for the message to finish sending.')
  if (!unsent(draft)) return switchDraft(route)
  if (parked.has(routeKey(route)))
    throw Error('That destination already has a draft. Open it in Chats.')
  draft.edit({ route })
}

export function hasParkedDrafts() {
  return [...parked.values()].some(unsent)
}

export function finishSend(owner: Draft, session: string | undefined, sent: Message) {
  const visible = owner === draft
  const { route, text, file } = owner.message
  const key = slot(route)
  owner.edit({
    text: text === sent.text ? '' : text,
    file: file === sent.file ? undefined : file,
  })
  owner.sending = undefined
  if (!unsent(owner)) {
    if (parked.get(key) === owner) parked.delete(key)
    if (visible && (route || parked.has('all'))) {
      switchDraft()
      if (!unsent(draft) && session) draft.bindSession(session)
      return true
    }
  } else if (route && session) {
    if (parked.get(key) === owner) parked.delete(key)
    if (!visible) parked.set('all', owner)
  }
  if (session) owner.bindSession(session)
  return visible
}
