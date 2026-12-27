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
