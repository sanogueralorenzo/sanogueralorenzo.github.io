import { toast } from '../ui'
import { currentDraft, destination } from './drafts'

let cached: { file: File; chat: string } | undefined
let saving = Promise.resolve()
export async function restoreFile() {
  if (!window.caches) return
  const owner = currentDraft()
  const chat = destination(owner.message)
  const response = await (await caches.open('draft')).match('/file')
  if (!response || response.headers.get('X-Chat') !== chat) return
  const blob = await response.blob()
  if (currentDraft() === owner && destination(owner.message) === chat && !owner.message.file) {
    const file = new File([blob], decodeURIComponent(response.headers.get('X-Name')!), { type: blob.type })
    owner.message = { ...owner.message, file }
    cached = { file, chat }
  }
}

export function saveDraft() {
  const { message } = currentDraft()
  const { text, session, route, request, file } = message
  localStorage.draft = JSON.stringify({ text, session, route, request })
  if (!window.caches) return
  const chat = destination(message)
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
