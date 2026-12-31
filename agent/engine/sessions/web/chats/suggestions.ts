import { ChevronDown, Folder, SquarePen, createElement } from 'lucide'
import { api } from '../connection'
import { revealCard } from '../conversation/scroll'
import { changeProject, newChat, replyTo } from '../composer'
import { currentDraft, destination } from '../composer/drafts'
import { $, button, el, toast } from '../ui'
import type { Card, Chat, Chats } from './types'
import type { Directory } from './directory'
import { projectLabel, providerBadge, threadButton } from './labels'
import { pickDestination } from './destinations'
import { age } from './shortcuts'

export function destinationBar(read: () => Chats, thread: (session?: string) => Card | undefined) {
  const input = $<HTMLTextAreaElement>('#compose textarea')
  const bar = $('#destination-bar')
  const reveal = $('#reveal-chat')
  const toggle = $('#destination')
  const list = $('#suggestions')
  const chevron = createElement(ChevronDown)
  let catalog: Promise<Directory> | undefined
  let target: string | undefined
  let query = ''
  let index = -1
  let observedCard: Element | null = null
  const visibility = new IntersectionObserver(entries => {
    for (const entry of entries) {
      if (entry.target === observedCard) bar.classList.toggle('in-view', entry.isIntersecting)
    }
  }, { root: $('main') })

  function trackSelection() {
    const card = document.querySelector('#timeline .current')
    if (card === observedCard) return
    visibility.disconnect()
    if (!card || !observedCard) bar.classList.toggle('in-view', !!card)
    observedCard = card
    if (card) visibility.observe(card)
  }

  function close() {
    list.hidden = true
    toggle.ariaExpanded = 'false'
    list.replaceChildren()
    catalog = undefined
    index = -1
  }

  function recent(project: string, selected?: string) {
    const { rows } = read()
    return rows.flatMap(({ session }) => {
      const card = thread(session)
      if (session === selected || !card?.configuredProject || card.project !== project) return []
      return [{ key: session, project, title: card.title, updated: card.completed ?? card.created }]
    })
  }

  function show(project: string, search?: string) {
    const { destinations } = read()
    if (!destinations) return
    const { route, session } = currentDraft().message
    const options = el('div', 'recents')
    list.replaceChildren(options)
    if (query && !search) {
      list.append(button('New chat in ' + projectLabel(project), () => {
        $<HTMLFormElement>('#composer').requestSubmit()
      }, SquarePen, true))
    } else if (!search) {
      list.append(button(route ? 'Change project or provider' : 'New chat…', () => {
        close()
        pickDestination(destinations, route ? changeProject : newChat)
      }, route ? Folder : SquarePen, true))
    }
    toggle.ariaExpanded = 'true'
    index = -1
    list.hidden = !!search

    function display(matches: Chat[]) {
      if (!list.contains(options)) return
      matches.sort((a, b) => b.updated - a.updated || b.key.localeCompare(a.key))
      for (const chat of matches.slice(0, search ? 4 : 3)) {
        const item = threadButton(chat.key, search ? chat : { ...chat, project: '' }, () => {
          close()
          replyTo(chat.key, { clearText: !!query, focus: true })
        })
        if (!search && chat.updated) item.append(el('small', 'chat-meta', age(chat.updated)))
        options.append(item)
      }
      if (search && !matches.length) options.append(el('p', '', 'No matching chats'))
      if (search && matches.length) {
        index = 0
        options.children[0].ariaCurrent = 'true'
      }
      list.hidden = false
    }

    const local = search ? [] : recent(project, session)
    if (local.length >= 3) return display(local)
    const request = catalog ??= api('directory', { since: 0 })
    void request.then(({ items }) => {
      const term = search?.slice(1).trim()
      display(items.filter(chat => term !== undefined
        ? chat.title.toLowerCase().includes(term)
        : chat.configuredProject && chat.project === project && chat.key !== session))
    }).catch(error => {
      if (!list.contains(options)) return
      if (!search) return display(local)
      close()
      toast(error)
    })
  }

  input.addEventListener('keydown', event => {
    if (event.isComposing || toggle.ariaExpanded !== 'true' || event.shiftKey || event.metaKey || event.ctrlKey) return
    const items = list.querySelectorAll<HTMLButtonElement>('.thread-button')
    if (event.key === 'Escape') close()
    else if (event.key === 'Enter') {
      if (index >= 0) items[index].click()
      else if (!query.startsWith('@')) return
    } else if (items.length && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
      items[index]?.removeAttribute('aria-current')
      const down = event.key === 'ArrowDown'
      index = index < 0 ? (down ? 0 : items.length - 1) : (index + (down ? 1 : -1) + items.length) % items.length
      items[index].ariaCurrent = 'true'
      items[index].scrollIntoView({ block: 'nearest' })
    } else return
    event.preventDefault()
    event.stopImmediatePropagation()
  }, true)

  function open() {
    if (query.startsWith('@')) return show('', query)
    const project = query || toggle.dataset.project
    if (!project) return toast('Waiting for Agent to connect.')
    show(project)
  }

  reveal.onclick = () => {
    close()
    if (observedCard) revealCard(observedCard)
  }
  toggle.onclick = () => toggle.ariaExpanded === 'true' ? close() : open()

  function render() {
    const { current, destinations } = read()
    if (!destinations) return
    const { message } = currentDraft()
    const { route, session } = message
    const selected = session && current?.session === session ? current : thread(session)
    const active = route ?? selected ?? destinations
    const provider = route?.provider ?? session ?? destinations.provider
    const title = session ? selected?.title || 'Untitled conversation' : 'New chat'
    const { icon, label } = providerBadge(provider, active.project)
    const name = el('span', 'thread-name', title)
    reveal.hidden = !session
    reveal.replaceChildren()
    reveal.ariaLabel = reveal.title = 'Go to ' + title
    toggle.replaceChildren(chevron)
    toggle.dataset.project = active.project
    toggle.ariaLabel = toggle.title = session ? 'Switch destination' : [label, title].join(' · ')
    const heading = session ? reveal : toggle
    heading.prepend(icon, el('span', 'destination-project', label), name)
    bar.hidden = !!session && !selected
    const key = destination(message)
    const switched = key !== target
    target = key
    if (switched) {
      close()
      query = ''
    }
    if (route && switched && !message.text && !message.file) show(route.project)
    if (switched) suggest()
  }

  function suggest() {
    const { destinations } = read()
    const { message, sending } = currentDraft()
    if (!destinations || destination(message) !== target) return
    const value = message.route || sending ? '' : input.value.toLowerCase()
    const project = destinations.projects.find(name => name === value)
    const next = project || (/^@[^\n]*$/.test(value) ? value : '')
    if (next !== query) {
      query = next
      if (project) show(project)
      else if (next) show('', next)
      else close()
    } else if (!next && (message.text || sending || message.file) && !list.hidden) close()
  }
  return { render, suggest, open, trackSelection }
}
