import { Copy, Image as Picture } from 'lucide'
import DOMPurify from 'dompurify'
import { Marked } from 'marked'
import { linkFiles, localPicture } from './files'
import { api } from './connection'
import { button, el, toast } from './ui'

export function copy(value: string) {
  return button(
    'Copy',
    async () => {
      await navigator.clipboard.writeText(value)
      toast('Copied')
    },
    Copy,
  )
}

const raster = /^data:image\/(png|jpeg|webp|gif|avif);base64,/i

function image(src: string, alt: string) {
  const img = el('img')
  img.alt = alt
  img.loading = 'lazy'
  img.referrerPolicy = 'no-referrer'
  img.onerror = () => img.replaceWith(alt || 'Image unavailable')
  img.src = src
  return img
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

function lazyImage(alt: string, source: () => Promise<string | undefined>) {
  const load = button(
    'Load image',
    async () => {
      const url = await source()
      load.replaceWith(url ? image(url, alt) : alt || 'Image unavailable')
    },
    Picture,
    true,
  )
  load.className = 'load-image'
  visible.observe(load)
  return load
}

export function nativeImage(id: string, index: number, previous?: HTMLElement) {
  const existing = previous?.querySelector('[data-image="' + index + '"]')
  if (existing) return existing
  const holder = el('div')
  holder.dataset.image = String(index)
  holder.append(
    lazyImage('Image', async () => {
      const { url } = await api('image', { key: id, index })
      if (!raster.test(url)) throw Error('Image unavailable.')
      return url
    }),
  )
  return holder
}

export function markdown(value: string, key: string) {
  const answer = el('div', 'answer')
  if (!value) return answer
  const images: { href: string; text: string }[] = []
  const parser = new Marked({
    walkTokens(token) {
      if (token.type === 'link' && token.href.startsWith('file:///')) token.href = token.href.slice(7)
    },
    renderer: {
      html: ({ text }) => text.replaceAll('&', '&amp;').replaceAll('<', '&lt;'),
      image: ({ href, text }) => '<span>' + (images.push({ href, text }) - 1) + '</span>',
    },
  })
  let html: string
  try {
    html = parser.parse(value, { async: false })
  } catch {
    answer.textContent = value
    return answer
  }
  answer.append(
    DOMPurify.sanitize(html, {
      RETURN_DOM_FRAGMENT: true,
      ALLOWED_TAGS: [
        'p',
        'br',
        'strong',
        'em',
        'del',
        'pre',
        'code',
        'blockquote',
        'a',
        'span',
        'ul',
        'ol',
        'li',
        'h1',
        'h2',
        'h3',
        'h4',
        'h5',
        'h6',
        'hr',
        'table',
        'thead',
        'tbody',
        'tr',
        'td',
        'th',
      ],
      ALLOWED_ATTR: ['href', 'start', 'class'],
    }) ?? el('p', '', value),
  )
  for (const slot of answer.querySelectorAll('span')) {
    const entry = images[Number(slot.textContent)]
    if (!entry) continue
    const { href, text } = entry
    if (raster.test(href)) slot.replaceWith(image(href, text))
    else if (key && localPicture(href)) {
      slot.replaceWith(
        lazyImage(text, () => api('file', { key, text: href }).then((file) => file.url, () => undefined)),
      )
    } else if (/^https:\/\//i.test(href) && URL.canParse(href)) {
      const load = button(
        'Load image from ' + new URL(href).hostname,
        () => {
          load.replaceWith(image(href, text))
        },
        Picture,
        true,
      )
      load.className = 'load-image'
      slot.replaceWith(load)
    } else slot.replaceWith(text || 'Image unavailable')
  }
  linkFiles(answer, key)
  for (const code of answer.querySelectorAll<HTMLElement>('pre code')) {
    const text = code.textContent || ''
    const language = code.className.replace('language-', '')
    if (language && text.length < 30000)
      void import('./highlight.js').then((m) => m.highlight(code, language, text)).catch(() => {})
    const head = el('div', 'language', language)
    head.append(copy(text))
    code.parentElement!.prepend(head)
  }
  return answer
}
