import { ArrowUp } from 'lucide'
import { deliver, sharedFile } from '../delivery'
import { button, dialog, el, sheet, toast } from '../ui'

export function chooseImage(signal: AbortSignal) {
  const picker = el('input')
  picker.type = 'file'
  picker.accept = 'image/*'
  return new Promise<File | undefined>(resolve => {
    function finish() {
      if (document.hidden && !signal.aborted) {
        document.addEventListener('visibilitychange', finish, { once: true, signal })
        return
      }
      signal.removeEventListener('abort', finish)
      resolve(picker.files?.[0])
    }
    picker.onchange = picker.oncancel = finish
    signal.addEventListener('abort', finish)
    picker.click()
  })
}

export function previewImage(file: File, session: string, signal: AbortSignal) {
  if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || !file.size || file.size > 6 * 1024 * 1024)
    throw Error('Choose a JPEG, PNG or WebP up to 6 MB.')
  const preview = el('img', 'call-image')
  preview.alt = file.name
  preview.src = URL.createObjectURL(file)
  const request = crypto.randomUUID()
  const send = button('Send image', async () => {
    const shared = await sharedFile(file)
    if (signal.aborted || !dialog.open || !preview.isConnected) return
    await deliver({ session, shared: [shared] }, request)
    if (!signal.aborted && preview.isConnected) {
      dialog.close()
      toast('Image sent to Codex')
    }
  }, ArrowUp, true)
  send.className = 'primary'
  sheet('Share with Codex?', preview, send)
  const close = () => {
    if (preview.isConnected) dialog.close()
  }
  signal.addEventListener('abort', close)
  dialog.addEventListener('close', () => {
    signal.removeEventListener('abort', close)
    URL.revokeObjectURL(preview.src)
    preview.remove()
    send.remove()
  }, { once: true })
}
