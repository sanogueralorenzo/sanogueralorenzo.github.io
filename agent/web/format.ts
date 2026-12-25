import { Copy, Image as Picture } from 'lucide'
import DOMPurify from 'dompurify'
import { Marked } from 'marked'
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

export function nativeImage(id: string, index: number, previous?: HTMLElement) {
  const existing = previous?.querySelector('[data-image="' + index + '"]')
  if (existing) return existing
  const holder = el('div')
  holder.dataset.image = String(index)
  const load = button(
    'Load image',
    async () => {
      const { url } = await api('image', { key: id, index })
      if (!raster.test(url)) throw Error('Image unavailable.')
      holder.replaceChildren(image(url, 'Image'))
    },
    Picture,
    true,
  )
  load.className = 'load-image'
  holder.append(load)
  visible.observe(load)
  return holder
}

export function markdown(value: string) {
  const answer = el('div', 'answer')
  if (!value) return answer
  const images: { href: string; text: string }[] = []
  const parser = new Marked({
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
  for (const link of answer.querySelectorAll('a')) {
    if (!/^https?:\/\//i.test(link.getAttribute('href') || '')) link.removeAttribute('href')
    link.target = '_blank'
    link.rel = 'noopener noreferrer'
  }
  for (const slot of answer.querySelectorAll('span')) {
    const entry = images[Number(slot.textContent)]
    if (!entry) continue
    const { href, text } = entry
    if (raster.test(href)) slot.replaceWith(image(href, text))
    else if (/^https:\/\//i.test(href) && URL.canParse(href)) {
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
