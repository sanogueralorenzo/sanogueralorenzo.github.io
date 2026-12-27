import { Image as Picture, Play } from 'lucide'
import { api } from '../connection'
import { button, dialog, el, sheet } from '../ui'

type Kind = 'image' | 'video' | 'audio'

export function mediaKind(path: string): Kind | undefined {
  if (/\.(png|jpe?g|jfif|webp|gif|avif|apng|bmp|svg)$/i.test(path)) return 'image'
  if (/\.(mp4|m4v|webm|mov|mkv|3gp|ogv)$/i.test(path)) return 'video'
  if (/\.(mp3|m4a|wav|ogg|oga|aac|flac|opus|weba)$/i.test(path)) return 'audio'
}

export function showMedia(kind: Kind, url: string, label: string, actions?: HTMLElement) {
  const view = el('div', 'media-view')
  const media = kind === 'image' ? el('img') : el(kind)
  media.setAttribute('aria-label', label)
  media.onerror = () => media.replaceWith(el('p', '', 'This ' + kind + ' cannot be displayed in this browser.'))
  view.append(media)
  if (actions) view.append(actions)
  sheet(label, view)
  if (media instanceof HTMLImageElement) {
    media.alt = label
    media.src = url
    return
  }
  media.controls = true
  media.setAttribute('playsinline', '')
  media.src = url
  void media.play().catch(() => {})
  dialog.addEventListener('close', () => {
    media.pause()
    media.removeAttribute('src')
    media.load()
  }, { once: true })
}

export function mediaLink(path: string, label = path) {
  const url = remoteURL(path)
  const kind = url && mediaKind(url.pathname)
  if (url && kind) return remoteMedia(url, kind, label)
}

function remoteURL(path: string) {
  if (/^https:\/\/\S+$/i.test(path)) return URL.parse(path)
}

export function embeddedLink(path: string, alt: string) {
  const url = remoteURL(path)
  if (!url) return
  const kind = mediaKind(url.pathname) || 'image'
  return remoteMedia(url, kind, (alt || 'Open ' + kind) + ' · ' + url.hostname)
}

function remoteMedia(url: URL, kind: Kind, label: string) {
  const open = button(label, () => {
    const original = el('a', '', 'Open original')
    original.href = url.href
    original.target = '_blank'
    original.rel = 'noopener noreferrer'
    showMedia(kind, url.href, label, original)
  }, kind === 'image' ? Picture : Play, true)
  open.className = 'file-link'
  open.title = url.href
  open.ariaHasPopup = 'dialog'
  return open
}

export function thumbnail(src: string, alt: string, open = () => showMedia('image', src, alt || 'Image')) {
  const image = el('img')
  image.alt = alt
  image.loading = 'lazy'
  image.referrerPolicy = 'no-referrer'
  const preview = button('', open)
  preview.className = 'thumbnail'
  preview.ariaHasPopup = 'dialog'
  preview.setAttribute('aria-label', alt ? 'Open image: ' + alt : 'Open image')
  image.onerror = () => preview.replaceWith(alt || 'Image unavailable')
  image.src = src
  preview.append(image)
  return preview
}

const visible = new IntersectionObserver(
  (entries) => {
    for (const { target, isIntersecting } of entries) {
      if (!target.isConnected || isIntersecting) visible.unobserve(target)
      if (isIntersecting && target instanceof HTMLButtonElement) target.click()
    }
  },
  { rootMargin: '200px' },
)

export function lazyImage(source: () => Promise<HTMLElement>) {
  const load = button('Load image', async () => load.replaceWith(await source()), Picture, true)
  load.className = 'load-image'
  visible.observe(load)
  return load
}

export const raster = /^data:image\/(png|jpeg|webp|gif|avif|bmp|apng);base64,/i

export function nativeImage(id: string, index: number, previous?: HTMLElement) {
  const existing = previous?.querySelector('[data-image="' + index + '"]')
  if (existing) return existing
  const holder = el('div')
  holder.dataset.image = String(index)
  holder.append(lazyImage(async () => {
    const { url } = await api('image', { key: id, index })
    if (raster.test(url)) return thumbnail(url, '')
    const remote = embeddedLink(url, '')
    if (remote) return remote
    throw Error('Image unavailable.')
  }))
  return holder
}
