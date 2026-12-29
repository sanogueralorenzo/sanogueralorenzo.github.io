import { Plus } from 'lucide'
import { api } from '../connection'
import { newChat, replyTo } from '../composer'
import { inTimeline } from '../composer/drafts'
import { $, button, el, toast } from '../ui'
import type { Chats } from './types'
import type { Directory } from './directory'
import { projectLabel, threadButton } from './labels'
import { pickDestination } from './newChat'

export function suggestions(read: () => Chats) {
  const input = $<HTMLTextAreaElement>('#compose textarea')
  const list = $('#suggestions')
  let catalog: Promise<Directory> | undefined
  let query = ''
  let index = 0

  function close() {
    list.hidden = true
    list.replaceChildren()
    catalog = undefined
  }

  input.addEventListener('keydown', event => {
    if (event.isComposing || !catalog || event.shiftKey || event.metaKey || event.ctrlKey) return
    const items = list.querySelectorAll('button')
    if (event.key === 'Escape') close()
    else if (event.key === 'Enter') {
      if (!list.hidden && !items.length) return
      if (!list.hidden) items[index].click()
    } else if (items.length && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
      items[index].removeAttribute('aria-current')
      index = (index + (event.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length
      items[index].ariaCurrent = 'true'
      items[index].scrollIntoView({ block: 'nearest' })
    } else return
    event.preventDefault()
    event.stopImmediatePropagation()
  }, true)

  return async () => {
    const { destinations } = read()
    const value = inTimeline() && destinations ? input.value.toLowerCase() : ''
    if (value === query) return
    query = value
    const project = destinations?.projects.find(name => name === value || projectLabel(name) === value)
    if (!destinations || (!project && !/^@[^\n]*$/.test(value))) return close()
    list.hidden = true
    try {
      const directory = catalog ??= api('directory', { since: 0 })
      const { items } = await directory
      if (catalog !== directory || query !== value) return
      const matches = items.filter(chat => project
        ? chat.project === project && (chat.configuredProject || project === '~')
        : chat.title.toLowerCase().includes(value.slice(1).trim()))
        .sort((a, b) => b.updated - a.updated).slice(0, 4)
      const options = matches.map(chat => threadButton(chat.key, chat, () => replyTo(chat.key, { clearText: true, focus: true })))
      if (project) options.push(button('New chat in ' + projectLabel(project), () => {
        pickDestination(destinations, route => {
          input.value = ''
          input.dispatchEvent(new Event('input'))
          newChat(route)
        }, undefined, project)
      }, Plus, true))
      list.replaceChildren(...options)
      if (!options.length) list.append(el('p', '', 'No matching chats'))
      else options[0].ariaCurrent = 'true'
      index = 0
      list.hidden = false
      list.scrollTop = 0
    } catch (error) {
      if (value === query) {
        close()
        toast(error)
      }
    }
  }
}
