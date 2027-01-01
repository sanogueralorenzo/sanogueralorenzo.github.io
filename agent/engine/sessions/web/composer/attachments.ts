import { AudioLines, Camera, FileText, Images, X } from 'lucide'
import { $, button, el, toast } from '../ui'
import { currentDraft } from './drafts'

const fileBox = $('#file')

export function attachments(changed: () => void) {
  function attach(added: File[], owner = currentDraft()) {
    const files = [...(owner.message.files ?? []), ...added]
    for (const file of added) {
      const limit = /^(video|audio)\//.test(file.type) ? 24 : 6
      if (!file.size || file.size > limit * 1024 * 1024)
        return toast('Choose a nonempty file up to ' + limit + ' MB.')
    }
    if (files.reduce((total, file) => total + file.size, 0) > 24 * 1024 * 1024)
      return toast('Attach up to 24 MB per message.')
    owner.edit({ files })
    if (currentDraft() === owner) {
      renderFiles()
      changed()
    }
  }

  function renderFiles() {
    const owner = currentDraft()
    const files = owner.message.files ?? []
    for (const preview of fileBox.querySelectorAll<HTMLMediaElement | HTMLImageElement>('img, audio'))
      URL.revokeObjectURL(preview.src)
    fileBox.replaceChildren()
    fileBox.hidden = !files.length
    files.forEach((file, index) => {
      const row = el('div')
      if (file.type.startsWith('image/')) {
        const image = el('img')
        image.src = URL.createObjectURL(file)
        image.alt = ''
        row.append(image)
      }
      if (file.type.startsWith('audio/')) {
        const player = el('audio')
        player.src = URL.createObjectURL(file)
        player.controls = true
        row.append(player)
      } else row.append(el('span', '', file.name))
      const remove = button('Remove attachment', () => {
        owner.edit({ files: files.filter((_, i) => i !== index) })
        renderFiles()
        changed()
      }, X)
      remove.ariaDescription = file.name
      row.append(remove)
      fileBox.append(row)
    })
  }

  function bar(recordAudio: () => void) {
    function picker(label: string, accept: string, kind: typeof Camera, capture = false) {
      return button(label, () => {
        const owner = currentDraft()
        const input = el('input')
        input.type = 'file'
        input.accept = accept
        input.multiple = !capture
        if (capture) input.setAttribute('capture', 'environment')
        owner.picking = new Promise<void>(resolve => {
          input.oncancel = input.onchange = () => {
            owner.picking = undefined
            if (input.files?.length) attach(Array.from(input.files), owner)
            else if (owner === currentDraft()) changed()
            resolve()
          }
        })
        input.click()
      }, kind)
    }

    const controls = el('div', 'attachments')
    controls.setAttribute('role', 'group')
    controls.setAttribute('aria-label', 'Attachments')
    if (navigator.maxTouchPoints) controls.append(picker('Camera', 'image/*', Camera, true))
    const audio = button('Record audio', recordAudio, AudioLines)
    controls.append(
      picker('Gallery', 'image/*,video/*', Images),
      picker('Files', 'image/*,video/*,audio/*,text/*,.pdf,.docx,.md,.json', FileText),
      audio,
    )
    return { controls, audio }
  }

  return { attach, renderFiles, bar }
}

export async function sharedDraft(share: string | null) {
  if (!share || !/^[a-f0-9-]{36}$/.test(share)) return
  const response = await fetch('/share/' + share, { cache: 'no-store' })
  if (!response.ok) throw Error('The share expired. Share it again.')
  const data = await response.formData()
  return {
    text: data.get('text') || data.get('title'),
    url: data.get('url'),
    file: data.get('file'),
  }
}
