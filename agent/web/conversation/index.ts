import { currentDraft } from '../composer/drafts'
import { bottom, nearBottom, updateScroll } from './scroll'
import { $, el } from '../ui'

const conversation = $('#conversation')
const transcript = $('#transcript')
const outgoing = el('section', 'bubble current')
const sending = el('span', 'work-text', 'Sending…')
sending.id = 'sending'
sending.setAttribute('role', 'status')

export function showConversation() {
  const { sending: request, message: { session } } = currentDraft()
  if (request && !document.getElementById('m-' + request)) {
    const card = $('#timeline > .current') || outgoing
    const article = card.querySelector('article') || card
    const working = article.querySelector('.work-label, .working.waiting')
    const host = working || article
    if (sending.parentElement !== host) {
      host.insertBefore(sending, working ? working.firstChild : article.querySelector(':scope > #activity'))
    }
    if (card === outgoing && !outgoing.isConnected) conversation.append(outgoing)
  } else sending.remove()
  if (!outgoing.contains(sending)) outgoing.remove()
  const chats = $('#timeline').childElementCount || $('#live').childElementCount
  conversation.hidden = !sending.isConnected && !transcript.childElementCount && !chats
  $('#empty').hidden = !conversation.hidden || !!session
}

export function renderSending() {
  const starting = !sending.isConnected
  if (starting && !currentDraft().sending) return
  showConversation()
  if (starting && sending.isConnected && $('#jump').hidden) bottom()
}

export function voiceReply(reply: HTMLElement | undefined, text: string) {
  const follow = nearBottom()
  if (!reply?.isConnected) {
    reply = el('p', 'answer')
    transcript.append(reply)
    showConversation()
  }
  reply.append(text)
  if (follow) bottom()
  else updateScroll()
  return reply
}
