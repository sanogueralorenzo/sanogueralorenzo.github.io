import { android, androidPost, desktop, native } from './native'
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
  older: { items: Card[]; next: string | null }
  history: { items: Row[]; more: boolean }
  directory: Directory
  archived: Directory
  pin: { pins: Shortcut[] }
  models: Settings & { models: Model[] }
  setModel: Settings
  notifications: { publicKey: string; enabled: boolean }
  dictate: { text: string }
  shorten: { text: string }
  file: FileInfo
  message: Row
  progress: string[]
  image: { url: string }
}

export function forget() {
  localStorage.removeItem('device')
  localStorage.removeItem('voice-history')
  localStorage.removeItem('draft')
  void window.caches?.delete('draft')
  void window.caches?.delete('sharing')
  location.replace('/')
}
export async function post(action: string, data: object = {}, signal?: AbortSignal) {
  const audio = data instanceof Blob
  const body = audio ? data : JSON.stringify({ action, ...data })
  const res = android ? await androidPost(android, body, action, signal) : await fetch(audio ? '/dictate' : '/api', {
    method: 'POST',
    cache: 'no-store',
    signal,
    headers: {
      'Content-Type': audio ? data.type.split(';')[0] : 'application/json',
      ...(audio && action === 'shorten' ? { 'X-Voice-Shorten': '1' } : {}),
      Authorization: 'Bearer ' + (desktop || localStorage.device || ''),
    },
    body,
  })
  if (!res.ok) {
    if (res.status === 401 && !native && action !== 'pair') forget()
    throw Error((await res.json().catch(() => null))?.error || 'Could not reach Agent.')
  }
  return res
}
export async function api<K extends keyof Replies>(action: K, data: object = {}, signal?: AbortSignal): Promise<Replies[K]> {
  const timeout = AbortSignal.timeout(100000)
  return (await post(action, data, signal ? AbortSignal.any([signal, timeout]) : timeout)).json()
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
