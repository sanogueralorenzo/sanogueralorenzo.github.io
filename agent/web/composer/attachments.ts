import { AudioLines, Camera, FileText, Images, X } from 'lucide'
import { $, button, el, toast } from '../ui'
import { currentDraft } from './drafts'
import { touch } from './input'

const fileBox = $('#file')

declare function showOpenFilePicker(): Promise<FileSystemFileHandle[]>

export function attachments(changed: () => void) {
  function attach(file?: File, owner = currentDraft()) {
    if (file) {
      const limit = /^(video|audio)\//.test(file.type) ? 24 : 6
      if (!file.size || file.size > limit * 1024 * 1024) {
        toast('Choose a nonempty file up to ' + limit + ' MB.')
        return false
      }
    }
    owner.file = file
    owner.request = undefined
    if (currentDraft() === owner) {
      renderFile()
      changed()
    }
    return true
  }
  function renderFile() {
    const file = currentDraft().file
    const preview = fileBox.querySelector<HTMLMediaElement | HTMLImageElement>('img, audio')
    if (preview) URL.revokeObjectURL(preview.src)
    fileBox.replaceChildren()
    fileBox.hidden = !file
    if (file) {
      if (file.type.startsWith('image/')) {
        const image = el('img')
        image.src = URL.createObjectURL(file)
        image.alt = ''
        fileBox.append(image)
      }
      if (file.type.startsWith('audio/')) {
        const player = el('audio')
        player.src = URL.createObjectURL(file)
        player.controls = true
        fileBox.append(player)
      } else fileBox.append(el('span', '', file.name))
      fileBox.append(button('Remove attachment', () => attach(), X))
    }
  }

  function bar(recordAudio: () => void) {
    function picker(label: string, accept: string, kind: typeof Camera, capture = false) {
      return button(label, () => {
        const owner = currentDraft()
        const input = el('input')
        input.type = 'file'
        input.accept = accept
        if (capture) input.setAttribute('capture', 'environment')
        owner.picking = true
        input.oncancel = input.onchange = () => {
          owner.picking = false
          if (input.files?.[0] && attach(input.files[0], owner)) return
          if (owner === currentDraft()) changed()
        }
        input.click()
      }, kind)
    }

    function filesButton() {
      if (!touch.matches || typeof showOpenFilePicker !== 'function')
        return picker('Files', 'image/*,video/*,audio/*,text/*,.pdf,.docx,.md,.json', FileText)
      return button('Files', async () => {
        const owner = currentDraft()
        owner.picking = true
        try {
          const [handle] = await showOpenFilePicker()
          attach(await handle.getFile(), owner)
        } catch (error) {
          if (!(error instanceof DOMException && error.name === 'AbortError')) throw error
        } finally {
          owner.picking = false
          if (owner === currentDraft()) changed()
        }
      }, FileText)
    }

    const controls = el('div', 'attachments')
    controls.setAttribute('role', 'group')
    controls.setAttribute('aria-label', 'Attachments')
    if (navigator.maxTouchPoints) controls.append(picker('Camera', 'image/*', Camera, true))
    controls.append(
      picker('Gallery', 'image/*,video/*', Images),
      filesButton(),
      button('Record audio', recordAudio, AudioLines),
    )
    return controls
  }

  return { attach, renderFile, bar }
}

export async function sharedDraft(share: string | null) {
  if (!window.caches || !share || !/^[a-f0-9-]{36}$/.test(share)) return
  const cache = await caches.open('sharing')
  const key = '/share/' + share
  const data = await (await cache.match(key))?.formData()
  if (!data) return
  return {
    text: data.get('text') || data.get('title'),
    url: data.get('url'),
    file: data.get('file'),
    remove: () => cache.delete(key),
  }
}
