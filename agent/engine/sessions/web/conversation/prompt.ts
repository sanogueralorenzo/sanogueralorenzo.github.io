import { marked } from 'marked'
import { Paperclip, createElement } from 'lucide'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { button, el, sheet } from '../ui'
import { fileLink } from './files'
import { markdown, previewText } from './format'
import { appendImages, mediaKind, mediaLink } from './media'

export async function showReference(id: string, quote = '') {
  const original = document.getElementById((document.querySelector('#history:modal') ? 'h-' : 'm-') + id)
  if (original) return original.scrollIntoView({ block: 'center' })
  const source = id ? await api('message', { key: id }) : { text: quote, answer: '' }
  sheet('Earlier message', el('p', '', source.text), markdown(source.answer, id))
}

function appendLinks(media: HTMLElement, text: string) {
  marked.walkTokens(marked.lexer(text), token => {
    if (token.type !== 'link' && token.type !== 'image') return
    const frame = mediaLink(token.href, token.text, token.type === 'image')
    if (frame) media.append(frame)
  })
}

export function appendPrompt(article: HTMLElement, row: Row, parent?: Row, previous?: HTMLElement) {
  if (row.deferred) {
    if (previous) article.append(...previous.querySelectorAll(':scope > :is(.prompt, .prompt-media)'))
    return
  }
  const { id, text, files, images, quote, steers } = row
  const attached = !!files.length || images.includes('upload')
  const original = text || files[0]?.name || (attached ? 'Image' : quote || row.parent ? 'Earlier message' : '')
  if (!original && !steers.length) return

  const old = previous?.querySelector<HTMLDetailsElement>(':scope > .prompt')
  const prompt = el('details', 'prompt')
  prompt.open = old?.open ?? false
  const summary = el('summary')
  summary.ariaDescription = steers.length ? 'Your messages' : 'Your message'
  const lines = el('span', 'prompt-text')
  if (original) lines.append(el('span', '', original))
  for (const steer of steers) lines.append(el('span', '', steer))
  summary.append(lines)
  if (attached) summary.append(createElement(Paperclip))
  prompt.append(summary)
  article.append(prompt)

  if (quote || row.parent) {
    const reference = button(
      previewText(quote || parent?.answer || parent?.text || 'Earlier message'),
      () => showReference(row.parent, quote),
    )
    reference.className = 'reference'
    reference.prepend(el('strong', '', quote === parent?.text ? 'You · ' : 'Agent · '))
    prompt.append(reference)
  }
  const existing = previous?.querySelector<HTMLElement>(':scope > .prompt-media')
  const media = existing || el('div', 'prompt-media')
  const links = old?.querySelectorAll(':scope > .attachment')
  let link = 0
  files.forEach(({ name, extension }, index) => {
    if (!extension) {
      if (text) prompt.append(el('small', '', name))
      return
    }
    const kind = mediaKind('.' + extension)
    if (kind && existing) return
    const target = kind ? media : prompt
    const cached = kind ? undefined : links?.[link++]
    target.append(cached ?? fileLink(id, '', name, kind, index))
  })
  appendImages(media, row, 'upload')
  if (!existing && text.includes('https://')) appendLinks(media, text)
  if (media.childElementCount) article.append(media)
}
