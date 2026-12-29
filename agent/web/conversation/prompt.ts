import { marked } from 'marked'
import { CornerDownRight, Paperclip, createElement } from 'lucide'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { button, el, sheet } from '../ui'
import { fileLink } from './files'
import { markdown } from './format'
import { appendImages, mediaKind, mediaLink } from './media'

function previewText(text: string) {
  const plain = text
    .replace(/^#+\s+/gm, '')
    .replace(/[*_`]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
  return plain.length > 100 ? plain.slice(0, 100).trimEnd() + '…' : plain
}

export async function showReference(id: string, quote = '') {
  const original = document.getElementById((document.querySelector('#history:modal') ? 'h-' : 'm-') + id)
  if (original) {
    const earlier = original.closest<HTMLDetailsElement>('.earlier-turns')
    if (earlier) earlier.open = true
    original.querySelector<HTMLButtonElement>(':scope > .reply-preview button[aria-expanded=false]')?.click()
    return original.scrollIntoView({ block: 'center' })
  }
  const source = id ? await api('message', { key: id }) : { text: quote, answer: '' }
  sheet('Earlier message', el('p', '', source.text), markdown(source.answer, id))
}

function disclosure(text: string) {
  const details = el('details', 'prompt')
  const summary = el('summary')
  summary.append(createElement(CornerDownRight), el('span', '', text))
  details.append(summary)
  return details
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
  const old = previous?.querySelectorAll<HTMLDetailsElement>(':scope > .prompt')
  const { id, text, file, images, quote, uploadExtension } = row
  const attached = !!file || !!uploadExtension || images.includes('upload')
  const hasPrompt = !!(text || attached || quote || row.parent)
  if (hasPrompt) {
    const prompt = disclosure(text || file || (attached ? 'Image' : 'Earlier message'))
    prompt.open = old?.[0]?.open ?? false
    if (attached) prompt.firstElementChild!.append(createElement(Paperclip))
    if (quote || row.parent) {
      const reference = button(
        previewText(quote || parent?.answer || parent?.text || 'Earlier message'),
        () => showReference(row.parent, quote),
      )
      reference.className = 'reference'
      reference.prepend(el('strong', '', quote === parent?.text ? 'You · ' : 'Agent · '))
      prompt.append(reference)
    }
    article.append(prompt)
    const existing = previous?.querySelector<HTMLElement>(':scope > .prompt-media')
    const media = existing || el('div', 'prompt-media')
    if (uploadExtension) {
      const kind = mediaKind('.' + uploadExtension)
      const target = kind ? media : prompt
      if (!target.querySelector('.attachment'))
        target.append(old?.[0]?.querySelector('.attachment') || fileLink(id, '', file, kind))
    } else if (text && file) prompt.append(el('small', '', file))
    appendImages(media, row, 'upload')
    if (!existing && text.includes('https://')) appendLinks(media, text)
    if (media.childElementCount) article.append(media)
  }
  for (const [index, steer] of row.steers.entries()) {
    const prompt = disclosure(steer)
    prompt.open = old?.[hasPrompt ? index + 1 : index]?.open ?? false
    article.append(prompt)
  }
}
