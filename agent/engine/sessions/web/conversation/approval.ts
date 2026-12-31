import type { Card } from '../chats/types'
import { api } from '../connection'
import { button, el } from '../ui'

export function appendApproval(container: HTMLElement, { id, turn, approval }: Card, readOnly = false) {
  if (!approval) return
  const panel = el('div', 'approval')
  panel.append(el('pre', '', approval.text))
  if (readOnly) panel.prepend(el('strong', '', 'Waiting for approval'))
  else {
    const decide = (allow: boolean) => api('approve', { key: id, turn, approvalId: approval.id, allow })
    const accept = button('Approve', () => decide(true))
    accept.className = 'primary'
    const choices = el('div', 'decisions')
    choices.append(accept, button('Decline', () => decide(false)))
    panel.append(choices)
  }
  container.append(panel)
}
