import { Download, ExternalLink, FileText, Image as Picture, Play, Share } from 'lucide'
import { api } from '../connection'
import { button, dialog, el } from '../ui'
import { embeddedLink, lazyImage, mediaKind, mediaLink, raster, showMedia, thumbnail } from './media'

function local(path: string) {
  return !/^(?:[a-z][\w+.-]*:|\/\/)/i.test(path) &&
    (mediaKind(path) || /\.(pdf|txt|docx|xlsx|pptx|csv|md)$/i.test(path))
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

async function openFile(trigger: HTMLElement, target: object, label: string) {
  const file: FileInfo = await api('file', target)
  if (!trigger.isConnected || (dialog.open && !dialog.contains(trigger))) return
  const controls = actions(file, target)
  const kind = mediaKind(file.name)
  if (!kind) return controls
  showMedia(kind, file.url, label, controls)
}

export function fileLink(key: string, path: string, label: string) {
  const target = { key, text: path }
  const holder = el('span', 'attachment')
  const kind = mediaKind(path || label)
  const open = button(label, async () => {
    if (holder.childElementCount > 1) {
      holder.replaceChildren(open)
      open.ariaExpanded = 'false'
      return
    }
    const controls = await openFile(open, target, label)
    if (!controls) return
    holder.append(controls)
    open.ariaExpanded = 'true'
  }, kind === 'image' ? Picture : kind ? Play : FileText, true)
  open.className = 'file-link'
  if (kind) open.ariaHasPopup = 'dialog'
  else open.ariaExpanded = 'false'
  if (path) open.title = path
  holder.append(open)
  return holder
}

export function embeddedMedia(key: string, href: string, alt: string) {
  if (raster.test(href)) return thumbnail(href, alt)
  const remote = embeddedLink(href, alt)
  if (remote) return remote
  const path = href.replace(/^file:\/\//, '')
  if (!key || !local(path)) return alt || 'Media unavailable'
  const label = alt || path.split('/').pop() || path
  if (mediaKind(path) !== 'image') return fileLink(key, path, label)
  const target = { key, text: path }
  return lazyImage(async () => {
    const file: FileInfo = await api('file', target)
    const preview = thumbnail(file.url, label, () => openFile(preview, target, label))
    return preview
  })
}

export function linkFiles(answer: HTMLElement, key: string) {
  const linked = new Set<string>()
  for (const link of answer.querySelectorAll('a')) {
    const path = link.getAttribute('href') || ''
    const label = link.textContent || path
    const media = mediaLink(path, label)
    if (key && local(path)) {
      linked.add(path)
      link.replaceWith(fileLink(key, path, label))
    } else if (media) link.replaceWith(media)
    else if (!/^https?:\/\//i.test(path)) link.removeAttribute('href')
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
