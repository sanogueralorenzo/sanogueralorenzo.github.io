interface Android {
  dialog(open: boolean): void
  preview(name: string, html: string): void
  prepare(id: string, content: string, mime: string, shorten: boolean): void
  subscribe(id: string): void
  cancel(id: string): void
}

const platform = window as Window & {
  AgentAndroid?: Android
  agentToken?: string
  agentUpdate?: (id: string, status: number, line: string | null) => void
}

export const android = platform.AgentAndroid
export const desktop = platform.agentToken
export const native = !!(android || desktop)

if (android) {
  document.body.classList.add('android')
  document.addEventListener('toggle', () => {
    android.dialog(!!document.querySelector('dialog[open], :popover-open'))
  }, true)
}

const streams = new Map<string, ReadableStreamDefaultController<Uint8Array>>()
if (android) platform.agentUpdate = (id, status, line) => {
  const stream = streams.get(id)
  if (!stream) return
  if (status === 200 && line !== null) {
    stream.enqueue(new TextEncoder().encode(line + '\n'))
    return
  }
  streams.delete(id)
  if (status === 200) stream.close()
  else stream.error(Error(line ? JSON.parse(line).error : 'Could not reach Agent.'))
}

export async function androidPost(client: Android, body: string | Blob, action: string, signal?: AbortSignal) {
  const id = crypto.randomUUID()
  if (typeof body === 'string') client.prepare(id, body, 'application/json', false)
  else {
    const bytes = new Uint8Array(await body.arrayBuffer())
    let data = ''
    for (let i = 0; i < bytes.length; i += 16384) data += String.fromCharCode(...bytes.subarray(i, i + 16384))
    client.prepare(id, btoa(data), body.type.split(';')[0], action === 'shorten')
  }
  const abort = () => {
    client.cancel(id)
    streams.get(id)?.close()
    streams.delete(id)
  }
  signal?.addEventListener('abort', abort, { once: true })
  try {
    signal?.throwIfAborted()
    if (action === 'watch' || action === 'voice') {
      return new Response(new ReadableStream<Uint8Array>({
        start(controller) {
          streams.set(id, controller)
          client.subscribe(id)
        },
        cancel() { streams.delete(id); client.cancel(id) },
      }))
    }
    return await fetch('/native/' + id, { cache: 'no-store', signal })
  } catch (e) {
    abort()
    throw e
  }
}
