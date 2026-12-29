import { projectLabel } from '../chats/labels'
import type { Card } from '../chats/types'
import { currentDraft } from '../composer/drafts'
import { deliver, uncertainDelivery } from '../delivery'
import { $, button, dialog, el, sheet, toast } from '../ui'
import { capture } from './index'

export async function dictateTo({ id, project, title }: Card) {
  if (currentDraft().sending || $('#compose').hidden || document.querySelector(':modal')) return
  const destination = [projectLabel(project), title].filter(Boolean).join(' · ')
  const result = await capture({ mode: 'dictate', destination }).catch(toast)
  if (!result || result instanceof File) return

  const message = { key: id, text: result.text }
  async function send(request: string = crypto.randomUUID()) {
    try {
      const { goal } = await deliver(message, request)
      if (goal) toast(goal.objective + ' · ' + goal.status)
    } catch (error) {
      offerSend('Retry', uncertainDelivery(error) ? request : undefined)
      toast(error)
    }
  }

  function offerSend(label: string, request?: string) {
    const action = button(label, () => {
      dialog.close()
      return send(request)
    })
    action.className = 'primary'
    sheet(destination, el('p', '', message.text), action)
  }

  if (result.send) await send()
  else offerSend('Send')
}
