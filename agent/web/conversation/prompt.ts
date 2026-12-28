import { CornerDownRight, Paperclip, createElement } from 'lucide'
import { api } from '../connection'
import type { Row } from '../chats/types'
import { button, el, sheet } from '../ui'
import { fileLink } from './files'
import { markdown } from './format'
import { mediaLink, nativeImage } from './media'

function previewText(text: string) {
  const plain = text
    .replace(/^#+\s+/gm, '')
    .replace(/[*_`]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
  return plain.length > 100 ? plain.slice(0, 100).trimEnd() + '…' : plain
}

export async function showReference(id: string, quote = '') {
  const original = document.getElementById('m-' + id)
  if (original) {
    const earlier = original.closest<HTMLDetailsElement>('.earlier-turns')
    if (earlier) earlier.open = true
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

export function appendPrompt(article: HTMLElement, row: Row, parent?: Row, previous?: HTMLElement) {
  const old = previous?.querySelectorAll<HTMLDetailsElement>(':scope > .prompt')
  if (row.deferred) {
    if (old) article.append(...old)
    return
  }
  const { id, text, file, images, quote } = row
  const attached = !!file || row.uploaded || images.includes('upload')
  if (text || attached || quote || row.parent) {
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
    if (row.uploaded)
      prompt.append(old?.[0]?.querySelector('.attachment') || fileLink(id, '', file))
    else if (text && file) prompt.append(el('small', '', file))
    for (const [index, kind] of images.entries()) {
      if (kind === 'upload') prompt.append(nativeImage(id, index, old?.[0]))
    }
    const media = old?.[0]?.querySelector(':scope > .inline-media') || mediaLink(text.trim())
    if (media) prompt.append(media)
    article.append(prompt)
  }
  for (const steer of row.steers) {
    const prompt = disclosure(steer)
    prompt.open = old?.[article.childElementCount]?.open ?? false
    article.append(prompt)
  }
}
