import { replyTo } from '../composer'
import { currentDraft, selectedSession } from '../composer/drafts'
import { api } from '../connection'
import { sessionLink } from '../conversation/files'
import { historyDialog } from '../conversation/history'
import { revealCard } from '../conversation/scroll'
import { dialog, toast } from '../ui'
import type { Chats, Thread } from './types'
import { pageSize } from './watch'

export function bindSessionLinks(read: () => Chats, thread: (session: string) => Thread | undefined) {
  let pending: AbortController | undefined
  document.addEventListener('click', async event => {
    if (event.defaultPrevented || !(event.target instanceof Element)) return
    const link = event.target.closest('a')
    const path = link?.getAttribute('href')?.toLowerCase()
    const match = path && sessionLink.exec(path)
    if (!link || !match) return
    event.preventDefault()
    pending?.abort()
    const provider = path.split(':', 1)[0]
    const { destinations } = read()
    if (!destinations) return toast('Waiting for Agent to connect.')
    const sessions = destinations.providers
      .filter(name => name === provider || name.startsWith(provider + '-'))
      .map(name => name + ':' + match[1])
    let session = sessions.find(key => thread(key))
    if (!session) {
      const draft = currentDraft()
      pending = new AbortController()
      const { signal } = pending
      for (let i = 0; !session && i < sessions.length; i += pageSize) {
        const keys = sessions.slice(i, i + pageSize)
        const result = await api('older', { sessions: keys }, signal).catch(() => null)
        if (signal.aborted || !link.isConnected || draft !== currentDraft()) return
        session = result?.items.find(row => keys.includes(row.session))?.session
      }
      if (!session) return toast('Could not find this chat in Agent.')
    }
    const current = session === selectedSession() && document.querySelector('#timeline .current')
    if (!current && !replyTo(session, { focus: false }))
      return toast('Finish sending or recording before switching chats.')
    dialog.close()
    historyDialog.close()
    if (current) revealCard(current)
  })
}
