import { Download, ExternalLink, FileText, Maximize2, Share, X } from 'lucide'
import { api } from '../connection'
import { button, el } from '../ui'
import { inlineMedia, lazyMedia, mediaKind, mediaLink, raster } from './media'
import { whenVisible } from './visible'

export const sessionLink = /^(?:codex:\/\/threads\/|claude:\/\/resume\?session=)([\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12})$/i

const html = /\.html?$/i

function local(path: string) {
  return !/^(?:[a-z][\w+.-]*:|\/\/)/i.test(path) &&
    (mediaKind(path) || html.test(path) || /\.(pdf|txt|docx|xlsx|pptx|csv|md)$/i.test(path))
}

export type FileInfo = { url: string; name: string; size: number; local: boolean; mac: boolean }

function previewFrame(url: string, name: string) {
  const frame = el('iframe')
  frame.title = name
  frame.sandbox.add('allow-scripts')
  frame.referrerPolicy = 'no-referrer'
  frame.src = url
  return frame
}

function previewDialog(name: string) {
  const viewer = el('dialog', 'file-preview')
  viewer.ariaLabel = name
  const title = el('div', 'title')
  title.append(el('h2', '', name), button('Close preview', () => viewer.close(), X))
  viewer.append(title)
  return viewer
}

function preview(file: FileInfo) {
  const viewer = previewDialog(file.name)
  viewer.append(previewFrame(file.url + '?preview', file.name))
  viewer.onclose = () => viewer.remove()
  document.body.append(viewer)
  viewer.showModal()
}

const loadVisualization = whenVisible(node => node.click())

export function visualizationPreview(key: string, path: string, label: string) {
  const holder = previewDialog(label)
  holder.classList.add('visualization')
  holder.open = true
  holder.onclose = () => { if (!holder.open) holder.open = true }
  const open = button(label, () => {
    holder.close()
    holder.showModal()
  }, Maximize2, true)
  open.ariaHasPopup = 'dialog'
  open.ariaLabel = 'Expand ' + label
  holder.prepend(open)
  const load = button('Loading preview…', async () => {
    try {
      const file = await api('file', { key, text: path })
      if (file.size > 1024 * 1024) throw Error('Visualization too large.')
      load.replaceWith(previewFrame(file.url + '?visualize', label))
    } catch (error) {
      const reason = error instanceof Error ? error.message : 'Preview unavailable.'
      load.textContent = reason + ' Retry'
    }
  })
  holder.append(load)
  loadVisualization(load)
  return holder
}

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

export function fileLink(key: string, path: string, label: string, kind = mediaKind(path), index?: number) {
  const target = { key, text: path, index }
  const holder = el('span', 'attachment')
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
    if (html.test(file.name)) return preview(file)
    const type = mediaKind(file.name)
    if (type) return holder.replaceChildren(inlineMedia(type, file.url, label))
    holder.append(actions(file, target))
    open.ariaExpanded = 'true'
  }, FileText, true)
  open.className = 'file-link'
  if (html.test(path)) open.ariaHasPopup = 'dialog'
  else open.ariaExpanded = 'false'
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
