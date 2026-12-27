import { AudioLines, Image as Picture, Play } from 'lucide'
import { api } from '../connection'
import { button, el } from '../ui'

type Kind = 'image' | 'video' | 'audio'

export function mediaKind(path: string): Kind | undefined {
  if (/\.(png|jpe?g|jfif|webp|gif|avif|apng|bmp|svg)$/i.test(path)) return 'image'
  if (/\.(mp4|m4v|webm|mov|mkv|3gp|ogv)$/i.test(path)) return 'video'
  if (/\.(mp3|m4a|wav|ogg|oga|aac|flac|opus|weba)$/i.test(path)) return 'audio'
}

function expand(image: HTMLImageElement) {
  const full = button('', () => full.hidePopover())
  full.popover = 'auto'
  full.className = 'full-image'
  full.autofocus = true
  full.setAttribute('aria-label', 'Close image')
  full.append(image.cloneNode())
  full.ontoggle = event => {
    if (event.newState === 'closed') full.remove()
  }
  image.parentElement!.after(full)
  full.showPopover()
}

function mediaFrame(kind: Kind) {
  const frame = el('span', 'inline-media')
  frame.dataset.kind = kind
  return frame
}

function sizeFrame(frame: HTMLElement, width: number, height: number) {
  if (width <= 0 || height <= 0 || !Number.isSafeInteger(width) || !Number.isSafeInteger(height)) return
  frame.style.setProperty('--ratio', String(width / height))
  frame.style.setProperty('--image-width', width + 'px')
}

function player(media: HTMLMediaElement, label: string, frame: HTMLElement) {
  media.preload = 'metadata'
  media.setAttribute('aria-label', label)
  frame.replaceChildren(media)
  if (!(media instanceof HTMLVideoElement)) {
    media.controls = true
    return
  }
  media.playsInline = true
  const play = button('Play video', () => media.play(), Play)
  play.className = 'play-video'
  media.onplay = () => {
    media.controls = true
    play.remove()
  }
  frame.append(play)
}

export function inlineMedia(kind: Kind, url: string, label: string, frame = mediaFrame(kind)) {
  const media = kind === 'image' ? el('img') : el(kind)
  if (media instanceof HTMLImageElement) {
    media.alt = label
    media.loading = 'lazy'
    media.referrerPolicy = 'no-referrer'
    media.onload = () => sizeFrame(frame, media.naturalWidth, media.naturalHeight)
    const preview = button('', () => expand(media))
    preview.className = 'thumbnail'
    preview.setAttribute('aria-label', label ? 'Open image: ' + label : 'Open image')
    preview.append(media)
    frame.replaceChildren(preview)
  } else player(media, label, frame)
  media.onerror = () => {
    const original = el('a', 'file-link', 'Open original ' + kind)
    original.href = url
    original.target = '_blank'
    original.rel = 'noopener noreferrer'
    frame.replaceChildren(original)
  }
  media.src = kind === 'video' && !url.includes('#') ? url + '#t=0.01' : url
  return frame
}

const icons = { image: Picture, video: Play, audio: AudioLines }

export function mediaLink(path: string, label = '', embedded = false) {
  if (!/^https:\/\/\S+$/i.test(path)) return
  const url = URL.parse(path)
  if (!url) return
  const kind = mediaKind(url.pathname) || (embedded ? 'image' : undefined)
  if (!kind) return
  const frame = mediaFrame(kind)
  const width = Number(url.searchParams.get('width') || url.searchParams.get('w'))
  const height = Number(url.searchParams.get('height') || url.searchParams.get('h'))
  sizeFrame(frame, width, height)
  const load = button('', () => inlineMedia(kind, url.href, label || kind, frame))
  load.className = 'load-media'
  load.title = label || url.href
  load.append(el('span', '', 'Load ' + kind), el('small', '', url.hostname))
  frame.append(load)
  return frame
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

export function lazyMedia(kind: Kind, source: () => Promise<HTMLElement>) {
  const frame = mediaFrame(kind)
  const load = button('Load ' + kind, async () => {
    try {
      frame.replaceWith(await source())
    } catch {
      load.textContent = 'Retry ' + kind
      load.removeAttribute('aria-label')
    }
  }, icons[kind])
  load.className = 'load-media'
  frame.append(load)
  visible.observe(load)
  return frame
}

export const raster = /^data:image\/(png|jpeg|webp|gif|avif|bmp|apng);base64,/i

export function nativeImage(id: string, index: number, previous?: HTMLElement) {
  const existing = previous?.querySelector('[data-image="' + index + '"]')
  if (existing) return existing
  const holder = el('div')
  holder.dataset.image = String(index)
  holder.append(lazyMedia('image', async () => {
    const { url } = await api('image', { key: id, index })
    if (raster.test(url)) return inlineMedia('image', url, '')
    const remote = mediaLink(url, '', true)
    if (remote) return remote
    throw Error('Image unavailable.')
  }))
  return holder
}
