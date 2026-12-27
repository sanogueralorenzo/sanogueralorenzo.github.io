import { Download, ExternalLink, FileText, Share } from 'lucide'
import { api } from '../connection'
import { button, el } from '../ui'
import { inlineMedia, lazyMedia, mediaKind, mediaLink, raster } from './media'

const sessionLink = /^(?:codex:\/\/threads\/|claude:\/\/resume\?session=)[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i

function local(path: string) {
  return !/^(?:[a-z][\w+.-]*:|\/\/)/i.test(path) &&
    (mediaKind(path) || /\.(pdf|txt|docx|xlsx|pptx|csv|md)$/i.test(path))
}

export type FileInfo = { url: string; name: string; size: number; local: boolean; mac: boolean }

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
  const kind = mediaKind(path || label)
  if (kind) {
    holder.append(lazyMedia(kind, async () => {
      const file = await api('file', target)
      return inlineMedia(mediaKind(file.name) || kind, file.url, label)
    }))
    return holder
  }
  const open = button(label, async () => {
    if (holder.childElementCount > 1) {
      holder.replaceChildren(open)
      open.ariaExpanded = 'false'
      return
    }
    const file = await api('file', target)
    const type = mediaKind(file.name)
    if (type) return holder.replaceChildren(inlineMedia(type, file.url, label))
    holder.append(actions(file, target))
    open.ariaExpanded = 'true'
  }, FileText, true)
  open.className = 'file-link'
  open.ariaExpanded = 'false'
  if (path) open.title = path
  holder.append(open)
  return holder
}

export function embeddedMedia(key: string, href: string, alt: string) {
  if (raster.test(href)) return inlineMedia('image', href, alt)
  const remote = mediaLink(href, alt, true)
  if (remote) return remote
  const path = href.replace(/^file:\/\//, '')
  if (!key || !local(path)) return alt || 'Media unavailable'
  const label = alt || path.split('/').pop() || path
  return fileLink(key, path, label)
}

export function linkFiles(answer: HTMLElement, key: string) {
  const linked = new Set<string>()
  for (const link of answer.querySelectorAll('a')) {
    const path = link.getAttribute('href') || ''
    if (sessionLink.test(path)) continue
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
