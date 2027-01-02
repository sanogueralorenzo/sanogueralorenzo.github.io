import { isActive, type Row } from '../chats/types'
import { api } from '../connection'
import { button, el } from '../ui'
import { previewText } from './format'
import { message } from './messages'
import { revealCard } from './scroll'

function preview(row: Row, expand: () => void) {
  const open = button('', expand)
  const prompt = row.steers.at(-1) || row.text || row.files[0]?.name || row.quote ||
    (row.images.includes('upload') ? 'Image' : '')
  const reply = row.answer || row.error ||
    (row.images.includes('generated') ? 'Image' : row.state === 'stopped' ? 'Stopped' : 'No reply')
  if (prompt) open.append(el('span', 'prompt', previewText(prompt)))
  const answer = el('span', 'answer')
  answer.append(el('span', 'reply-preview', previewText(reply, 400)))
  open.append(answer)
  open.ariaDescription = 'Show both turns'
  return open
}

export function recentTurns(row: Row, previous: Row | undefined) {
  const earlier = el('div', 'previous-turn')
  const cached = previous?.id === row.previous && previous.session === row.session && !previous.deferred && !isActive(previous)
  let prior: Row | null | undefined = cached ? previous : undefined
  let expanded = false
  let loading = false
  let full: HTMLElement | undefined
  let compact: HTMLElement | undefined

  function toggle() {
    const title = earlier.parentElement?.querySelector<HTMLButtonElement>('.card-title')
    if (compact?.matches(':focus-visible')) title?.focus({ preventScroll: true })
    title?.click()
  }

  earlier.onclick = ({ target }) => {
    if (!(target instanceof Element) || !full?.contains(target) || !getSelection()?.isCollapsed) return
    if (target.closest('a, button, input, details, pre, table, dialog, .inline-media')) return
    toggle()
  }

  async function load() {
    loading = true
    earlier.textContent = 'Loading previous turn…'
    try {
      prior = await api('previous', { key: row.id })
    } catch {
      earlier.replaceChildren(button('Retry loading previous turn', load))
      return
    } finally {
      loading = false
    }
    if (!earlier.isConnected) return
    const card = earlier.parentElement!
    const top = card.getBoundingClientRect().top
    display()
    if (expanded && top >= 0 && top < window.innerHeight) revealCard(card, top)
  }

  function display() {
    if (prior === null) return earlier.remove()
    if (!prior) {
      if (!loading) void load()
      return
    }
    const content = expanded
      ? full ??= message(prior, { readOnly: true })
      : compact ??= preview(prior, toggle)
    if (earlier.firstChild !== content) earlier.replaceChildren(content)
  }

  function render(card: HTMLElement, current: Row) {
    const title = card.querySelector<HTMLButtonElement>('.card-title')!
    const active = isActive(current)
    card.classList.toggle('expanded', expanded)
    card.classList.toggle('in-progress', active)
    title.ariaExpanded = String(expanded)
    title.ariaDescription = expanded ? 'Hide context' : current.earlier ? 'Show last two turns' : 'Show prompt and progress'
    title.onclick = () => {
      const top = card.getBoundingClientRect().top
      expanded = !expanded
      render(card, current)
      revealCard(card, top)
    }
    if (!current.earlier || prior === null || !(expanded || active)) return earlier.remove()
    if (earlier.parentElement !== card) card.querySelector('.source')!.after(earlier)
    display()
  }

  return { id: row.id, render }
}
