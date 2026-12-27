export type Goal = { status: string; objective: string; createdAt: number }
export type Thread = { title: string; project: string; unread?: string | null }
export type Shortcut = Thread & { key: string; updated: number }
export type Route = { provider: string; project: string }
export type Destinations = Route & { providers: string[]; projects: string[] }
export type Row = Thread & {
  session: string
  model?: string | null
  effort?: string | null
  configuredProject: boolean
  progress?: string | null
  progressCount: number
  durationMs: number | null
  earlier: boolean
  previous: string | null
  id: string
  text: string
  answer: string
  images: ('upload' | 'generated')[]
  quote: string
  steers: string[]
  state: string
  error: string
  file: string
  uploaded: boolean
  parent: string
  created: number
  canStop: boolean
  turn: string | null
  codex: boolean
  approval?: { id: string; text: string }
  goal?: Goal
  queue?: { id: string; text: string; editable: boolean }[]
  recovery?: { id: string; text: string }
}
export type Recent = Pick<Row, 'id' | 'session' | 'created' | 'state' | 'unread'>
export type Updates = {
  current?: Row
  recent?: Recent[]
  problem?: string
  pins?: Shortcut[]
  active: boolean
  computer?: string
  destinations?: Destinations
}
export function forget() {
  localStorage.removeItem('device')
  localStorage.removeItem('draft')
  void window.caches?.delete('draft')
  void window.caches?.delete('sharing')
  location.replace('/')
}
export async function post(action: string, data: object = {}, signal?: AbortSignal) {
  const audio = data instanceof Blob
  const res = await fetch(audio ? '/dictate' : '/api', {
    method: 'POST',
    cache: 'no-store',
    signal,
    headers: {
      'Content-Type': audio ? data.type.split(';')[0] : 'application/json',
      Authorization: 'Bearer ' + (localStorage.device || ''),
    },
    body: audio ? data : JSON.stringify({ action, ...data }),
  })
  if (!res.ok) {
    if (res.status === 401 && action !== 'pair') forget()
    throw Error((await res.json().catch(() => null))?.error || 'Could not reach Agent.')
  }
  return res
}
export async function api(action: string, data: object = {}, signal?: AbortSignal) {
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
export function watch(session: string | undefined, update: (changes: Updates) => void, status: (s: string) => void) {
  let controller: AbortController | undefined
  let tries = 0
  let retry = 0
  function sleep() {
    controller?.abort()
    controller = undefined
    clearTimeout(retry)
  }
  async function connect() {
    sleep()
    if (document.hidden || !navigator.onLine) return
    const active = new AbortController()
    controller = active
    let timer = 0
    function heartbeat() {
      clearTimeout(timer)
      timer = window.setTimeout(() => active.abort(), 65000)
    }
    try {
      heartbeat()
      const response = await post('watch', { session }, active.signal)
      if (active.signal.aborted) return
      const version = response.headers.get('x-agent-ui')
      if (version && version !== document.documentElement.dataset.version) {
        sleep()
        location.reload()
        return
      }
      for await (const data of events<Updates>(response, heartbeat)) {
        if (active.signal.aborted) return
        tries = 0
        if (!data.active) clearTimeout(timer)
        status(data.problem || '')
        session ??= data.current?.session
        update(data)
      }
    } catch (e) {
      if (!(e instanceof TypeError) && !active.signal.aborted) console.error(e)
    } finally {
      active.abort()
      clearTimeout(timer)
      if (controller === active) {
        status('Reconnecting… Your draft is saved on this device.')
        retry = window.setTimeout(connect, Math.min(15000, 500 * 2 ** tries++))
      }
    }
  }
  window.addEventListener('online', connect)
  window.addEventListener('offline', sleep)
  window.addEventListener('pagehide', sleep)
  window.addEventListener('pageshow', (e) => {
    if (e.persisted) connect()
  })
  document.addEventListener('visibilitychange', connect)
  void connect()
  return (next?: string) => {
    session = next
    tries = 0
    void connect()
  }
}
