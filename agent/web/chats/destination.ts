import { ArrowLeft, Reply, X, createElement } from 'lucide'
import { allChats, clearReply, selectChat } from '../composer'
import { currentDraft, inTimeline, locked } from '../composer/drafts'
import { $, button, el } from '../ui'
import { providerBadge, threadName } from './labels'
import type { Row, Thread } from './types'

export function identity(key: string, thread: Thread, prompt?: string) {
  const { icon, label } = providerBadge(key, thread.project)
  const title = thread.title || 'Untitled conversation'
  const repeated = label && prompt?.trimStart().replace(/\s+/g, ' ').startsWith(title)
  return [icon, threadName(repeated ? label : [label, title].filter(Boolean).join(' · '))]
}

export function destination(openChats: () => void) {
  const bar = $('#destination')
  const back = button('All chats', allChats, ArrowLeft, true)
  const browse = button('All chats', openChats)
  const clear = button('Cancel reply', clearReply, X)
  const target = button('', () => selectChat(currentDraft().session!))
  target.className = 'reply-target'
  const name = el('span', 'thread-name')
  const direction = createElement(Reply)
  let previous: Thread | undefined
  let session: string | undefined
  let timeline: boolean | undefined

  return (current?: Row, fallback?: Thread) => {
    const draft = currentDraft()
    const all = inTimeline()
    if (all !== timeline) {
      timeline = all
      bar.replaceChildren(...(all ? [browse, target, clear] : [back, name]))
    }
    const row = current?.session === draft.session ? current : fallback
    if (session !== draft.session || previous?.title !== row?.title || previous?.project !== row?.project) {
      previous = row
      session = draft.session
      if (row && session) {
        target.replaceChildren(direction, ...identity(session, row))
        target.ariaLabel = target.title = 'Replying to ' + target.textContent
        name.textContent = target.textContent
      }
    }
    bar.inert = !!draft.recording
    bar.hidden = all && !draft.session && !row
    bar.classList.toggle('locked', locked())
    target.hidden = name.hidden = !row || !session
    clear.hidden = !draft.reply
  }
}
