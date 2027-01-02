import type { Directory } from './chats/directory'
import type { Model, Settings } from './chats/models'
import type { Card, Route, Row, Shortcut } from './chats/types'
import type { Goal } from './conversation/activity/goal'
import type { FileInfo } from './conversation/files'

type Delivery =
  | { id: string; session: string | null; goal: Goal | null; route?: never }
  | { route: Route; id?: never; session?: never; goal?: never }

type Confirmation = 'archive' | 'unarchive' | 'approve' | 'disconnect' | 'dismissSteer' | 'editQueued' | 'markRead' |
  'openFile' | 'removeQueued' | 'setDefault' | 'steer' | 'stop' | 'subscribe'
export type GoalAction = 'clearGoal' | 'editGoal' | 'pauseGoal' | 'resumeGoal'

type Replies = Record<Confirmation, void> & Record<GoalAction, { goal: Goal | null }> & {
  pair: { token: string }
  send: Delivery
  receipt: Delivery
  suggestion: string
  older: { items: Card[]; next: string | null }
  directory: Directory
  archived: Directory
  pin: { pins: Shortcut[] }
  models: Settings & { models: Model[] }
  setModel: Settings
  notifications: { publicKey: string }
  file: FileInfo
  message: Row
  progress: string[]
  image: { url: string }
}

export function forget() {
  localStorage.removeItem('device')
  location.replace('/')
}
async function request(action: string, body: string | Blob, signal?: AbortSignal, provider?: string) {
  const url = body instanceof Blob ? '/dictate' + (action === 'shorten' ? '?shorten' : '') : '/api'
  const res = await fetch(url, {
    method: 'POST',
    cache: 'no-store',
    signal,
    headers: {
      'Content-Type': body instanceof Blob ? body.type.split(';')[0] : 'application/json',
      ...(provider && { 'X-Agent-Provider': provider }),
      Authorization: 'Bearer ' + (localStorage.device || ''),
    },
    body,
  })
  if (!res.ok) {
    if (res.status === 401 && action !== 'pair') forget()
    if (res.status >= 500 && (action === 'send' || action === 'receipt')) throw Error('Delivery unconfirmed.')
    throw Error((await res.json().catch(() => null))?.error || 'Could not reach Agent.')
  }
  return res
}
export function post(action: string, data: object = {}, signal?: AbortSignal) {
  return request(action, JSON.stringify({ action, ...data }), signal)
}
function deadline(signal?: AbortSignal) {
  const timeout = AbortSignal.timeout(100000)
  return signal ? AbortSignal.any([signal, timeout]) : timeout
}
export async function dictate(action: 'dictate' | 'shorten', audio: Blob, provider: string, signal: AbortSignal): Promise<{ text: string }> {
  return (await request(action, audio, deadline(signal), provider)).json()
}
export async function api<K extends keyof Replies>(action: K, data: object = {}, signal?: AbortSignal): Promise<Replies[K]> {
  return (await post(action, data, deadline(signal))).json()
}
export async function* events<T>(response: Response, heartbeat: () => void): AsyncGenerator<T> {
  if (!response.body) throw Error('Agent returned an empty response.')
  const reader = response.body.getReader()
  const decoder = new TextDecoder()
  let buf = ''
  while (true) {
    const { value, done } = await reader.read()
    if (done) return
    heartbeat()
    buf += decoder.decode(value, { stream: true })
    const lines = buf.split('\n')
    buf = lines.pop()!
    for (const line of lines) if (line) yield JSON.parse(line)
  }
}
