import { Copy } from 'lucide'
import DOMPurify from 'dompurify'
import { Marked } from 'marked'
import { whenVisible } from './visible'
import { embeddedMedia, linkFiles, visualizationPreview } from './files'
import { button, el, toast } from '../ui'

const highlight = whenVisible(code => {
  void import('./highlight.js').then(m => m.highlight(code)).catch(() => {})
})

const visualization = /^ *\ue200visualize\ue202([^\n\ue201]+)\ue201 *(?:\n|$)/

function parseVisualization(data: string) {
  try {
    const { path, title } = JSON.parse(data)
    if (typeof path === 'string' && /\.html?$/i.test(path)) {
      const name = path.split('/').pop()!.replace(/\.html?$/i, '').replace(/[-_]/g, ' ')
      const label = typeof title === 'string' ? title.trim() : ''
      return { href: path, text: label || name.replace(/^./, c => c.toUpperCase()) || 'Visualization' }
    }
  } catch {}
}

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
    .replace(/\ue200visualize\ue202([^\n\ue201]*)(?:\ue201|$)/g, (_, data) => parseVisualization(data)?.text || 'Visualization')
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
  const embeds: { href: string; text: string; visualization?: boolean }[] = []
  const slot = (entry: typeof embeds[number]) => '<span>' + (embeds.push(entry) - 1) + '</span>'
  const parser = new Marked({
    walkTokens(token) {
      if (token.type === 'link' && token.href.startsWith('file:///')) token.href = token.href.slice(7)
    },
    renderer: {
      html: ({ text }) => text.replaceAll('&', '&amp;').replaceAll('<', '&lt;'),
      image: ({ href, text }) => slot({ href, text }),
    },
  })
  parser.use({ extensions: [{
    name: 'visualization',
    level: 'block',
    start: source => source.indexOf('\ue200visualize\ue202'),
    tokenizer(source) {
      const match = visualization.exec(source)
      if (match) return { type: 'visualization', raw: match[0], data: match[1] }
    },
    renderer(token) {
      const entry = parseVisualization(token.data)
      return entry && key ? slot({ ...entry, visualization: true }) : 'Visualization unavailable'
    },
  }] })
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
    const entry = embeds[Number(slot.textContent)]
    if (!entry) continue
    const { href, text } = entry
    const link = slot.closest('a')
    if (link) slot.replaceWith(text || link.getAttribute('href') || 'Image')
    else if (entry.visualization) slot.replaceWith(visualizationPreview(key, href, text))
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
