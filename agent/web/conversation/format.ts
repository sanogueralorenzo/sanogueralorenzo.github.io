import { Copy } from 'lucide'
import DOMPurify from 'dompurify'
import { Marked } from 'marked'
import { whenVisible } from './visible'
import { embeddedMedia, linkFiles } from './files'
import { button, el, toast } from '../ui'

const highlight = whenVisible(code => {
  void import('./highlight.js').then(m => m.highlight(code)).catch(() => {})
})

function copy(value: string) {
  return button(
    'Copy',
    async () => {
      await navigator.clipboard.writeText(value)
      toast('Copied')
    },
    Copy,
    true,
  )
}

export function previewText(text: string, limit = 100) {
  const plain = text
    .replace(/!?\[([^\]]*)\]\([^)]+\)/g, '$1')
    .replace(/^#+\s+/gm, '')
    .replace(/[*_`]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
  return plain.length > limit ? plain.slice(0, limit).trimEnd() + '…' : plain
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
      ALLOWED_URI_REGEXP: /^(?:(?:https?|codex|claude):\/\/|(?![a-z][\w+.-]*:))/i,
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
        'input',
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
      ALLOWED_ATTR: ['href', 'start', 'class', 'type', 'checked', 'disabled', 'align'],
    }) ?? el('p', '', value),
  )
  for (const slot of answer.querySelectorAll('span')) {
    const entry = images[Number(slot.textContent)]
    if (!entry) continue
    const { href, text } = entry
    const link = slot.closest('a')
    if (link) slot.replaceWith(text || link.getAttribute('href') || 'Image')
    else slot.replaceWith(embeddedMedia(key, href, text))
  }
  linkFiles(answer, key)
  for (const code of answer.querySelectorAll<HTMLElement>('pre code')) {
    const text = code.textContent || ''
    const language = code.className.replace('language-', '')
    if (language && text.length < 30000) highlight(code)
    const head = el('div', 'language', language || 'Code')
    head.append(copy(text))
    code.parentElement!.prepend(head)
  }
  return answer
}
