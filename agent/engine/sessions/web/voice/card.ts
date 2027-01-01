import { projectLabel } from '../chats/labels'
import type { Card } from '../chats/types'
import { replyTo } from '../composer'
import { deliver, uncertainDelivery } from '../delivery'
import { button, dialog, el, sheet, toast } from '../ui'
import { capture } from './index'

export async function dictateTo({ session, project, title }: Card) {
  if (document.querySelector(':modal') || !replyTo(session, { focus: false })) return
  const destination = [projectLabel(project), title].filter(Boolean).join(' · ')
  await capture({ mode: 'dictate', destination, onTranscript }).catch(toast)

  async function onTranscript(text: string, sendNow: boolean) {
    const message = { session, direct: true, text }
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

    if (sendNow) await send()
    else offerSend('Send')
  }
}
