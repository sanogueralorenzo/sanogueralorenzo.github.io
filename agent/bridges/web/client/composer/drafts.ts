import type { Route } from '../chats/types'

type Message = Readonly<{
  text: string
  session?: string
  route?: Route
  files?: readonly File[]
  direct?: boolean
  request?: string
}>

class Draft {
  constructor(public message: Message) {}
  picking?: Promise<void>
  sending?: string
  failure?: string
  recording?: boolean

  get busy() {
    return !!(this.picking || this.recording || this.sending)
  }

  get hasContent() {
    return !!(this.message.text || this.message.files?.length)
  }

  edit(changes: Partial<Omit<Message, 'request'>>) {
    this.failure = undefined
    this.message = { ...this.message, ...changes, request: undefined }
  }

  bindSession(session: string) {
    this.message = { ...this.message, session, route: undefined }
  }

  fail(reason: string, uncertain: boolean) {
    if (!uncertain) this.message = { ...this.message, request: undefined }
    this.failure = reason
  }

  beginSend() {
    const { text, files } = this.message
    if (this.sending || (!text.trim() && !files?.length)) return
    const request = this.message.request ?? crypto.randomUUID()
    const sent = { ...this.message, request } as const
    this.failure = undefined
    this.message = sent
    this.sending = request
    return sent
  }
}

const parked = new Map<string, Draft>()
let draft = new Draft({ text: '' })

export function currentDraft() {
  return draft
}

function routeKey(route: Route) {
  return `new:${route.provider}/${route.project}`
}

export function destination({ route, session }: Pick<Message, 'route' | 'session'>) {
  return route ? routeKey(route) : session ?? ''
}

export function selectedSession() {
  return draft.message.session
}

function unsent(d: Draft) {
  return d.hasContent || d.busy
}

export function switchDraft(target: Pick<Message, 'route' | 'session'>) {
  const key = destination(target)
  if (key && key === destination(draft.message)) return
  if (unsent(draft)) parked.set(destination(draft.message), draft)
  draft = parked.get(key) ?? new Draft({ ...target, text: '' })
  parked.delete(key)
}

export function hasDraft(session: string) {
  return selectedSession() === session ? unsent(draft) : parked.has(session)
}

export function newDrafts() {
  return Array.from(parked.values()).flatMap(({ message: { route, text, files } }) => {
    const label = text.trim().slice(0, 100) || files?.[0]?.name
    return route && label ? [{ route, label }] : []
  })
}

export function changeRoute(route: Route) {
  if (draft.message.session || draft.sending) throw Error('Wait for the message to finish sending.')
  if (!unsent(draft)) return switchDraft({ route })
  if (parked.has(routeKey(route)))
    throw Error('That destination already has a draft. Open it in Chats.')
  draft.edit({ route })
}

export function hasUnsentDrafts() {
  return unsent(draft) || [...parked.values()].some(unsent)
}

export function finishSend(owner: Draft, session: string | undefined, sent: Message) {
  const visible = owner === draft
  const { text, files } = owner.message
  const key = destination(sent)
  owner.edit({
    text: text === sent.text ? '' : text,
    files: files?.filter(file => !sent.files?.includes(file)),
    direct: undefined,
  })
  owner.sending = undefined
  if (session) owner.bindSession(session)
  if (!visible) {
    parked.delete(key)
    if (unsent(owner)) parked.set(destination(owner.message), owner)
  }
  return visible
}
