import { Download, ExternalLink, FileText, Play, Share } from 'lucide'
import { api } from '../connection'
import { button, el, toast } from '../ui'

const video = /\.(mp4|m4v|webm|mov|mkv|3gp)$/i
const audio = /\.(mp3|m4a|wav|ogg|aac|flac|opus)$/i
const picture = /\.(png|jpg|jpeg|webp|gif|avif)$/i

function local(path: string) {
  return (
    !/^(?:[a-z][\w+.-]*:|\/\/)/i.test(path) &&
    (video.test(path) || audio.test(path) || picture.test(path) || /\.(pdf|txt|docx|xlsx|pptx|csv|md)$/i.test(path))
  )
}

export function localPicture(path: string) {
  return picture.test(path) && local(path.replace(/^file:\/\//, ''))
}

type FileInfo = { url: string; name: string; size: number; local: boolean; mac: boolean }

function actions(file: FileInfo, target: object) {
  const bar = el('span', 'file-actions')
  if (file.local) {
    bar.append(
      button(file.mac ? 'Open on Mac' : 'Open on host', () => api('openFile', target), ExternalLink, true),
    )
  }
  bar.append(
    button('Download', () => {
      const a = el('a')
      a.href = file.url
      a.download = file.name
      a.click()
    }, Download, true),
  )
  if (navigator.canShare && file.size <= 24 * 1024 * 1024) {
    bar.append(
      button('Share', async () => {
        const res = await fetch(file.url)
        if (!res.ok) throw Error('Reopen the file to share it.')
        const blob = await res.blob()
        const files = [new File([blob], file.name, { type: blob.type })]
        if (!navigator.canShare({ files })) throw Error('Download this file to share it.')
        try {
          await navigator.share({ files })
        } catch (err) {
          if (!(err instanceof DOMException && err.name === 'AbortError')) throw err
        }
      }, Share, true),
    )
  }
  return bar
}

export function fileLink(key: string, path: string, label: string) {
  const target = { key, text: path }
  const holder = el('span', 'attachment')
  const open = button(label, async () => {
    if (holder.childElementCount > 1) {
      holder.querySelector<HTMLMediaElement>('video, audio')?.pause()
      holder.replaceChildren(open)
      open.setAttribute('aria-expanded', 'false')
      return
    }
    const file: FileInfo = await api('file', target)
    const view = el('span', 'file-view')
    let player: HTMLMediaElement | undefined
    if (video.test(file.name) || audio.test(file.name)) {
      player = el(video.test(file.name) ? 'video' : 'audio')
      player.controls = true
      player.setAttribute('playsinline', '')
      player.setAttribute('aria-label', file.name)
      player.onerror = () => player?.replaceWith(el('small', '', 'Download to play this file.'))
      player.src = file.url
      view.append(player)
    } else if (picture.test(file.name)) {
      const img = el('img')
      img.alt = file.name
      img.src = file.url
      view.append(img)
    }
    view.append(actions(file, target))
    holder.append(view)
    open.setAttribute('aria-expanded', 'true')
    if (player) {
      void player.play().catch((err) => {
        if (err.name === 'NotAllowedError') toast('Tap play to start playback.')
      })
      player.scrollIntoView({ block: 'nearest' })
    }
  }, video.test(path || label) || audio.test(path || label) ? Play : FileText, true)
  open.className = 'file-link'
  open.setAttribute('aria-expanded', 'false')
  if (path) open.title = path
  holder.append(open)
  return holder
}

export function linkFiles(answer: HTMLElement, key: string) {
  const linked = new Set<string>()
  for (const link of answer.querySelectorAll('a')) {
    const path = link.getAttribute('href') || ''
    if (key && local(path)) {
      linked.add(path)
      link.replaceWith(fileLink(key, path, link.textContent || path))
    } else if (!/^https?:\/\//i.test(path)) link.removeAttribute('href')
    else {
      link.target = '_blank'
      link.rel = 'noopener noreferrer'
    }
  }
  if (!key) return
  for (const node of answer.querySelectorAll('code, p')) {
    if (node.closest('pre, a') || node.childElementCount) continue
    const text = node.textContent.trim()
    if (linked.has(text)) continue
    if (/^(\/|~\/|\.\/|file:\/\/\/)/.test(text) && local(text.replace(/^file:\/\//, '')))
      node.replaceChildren(fileLink(key, text, text))
  }
}
