import { currentDraft } from '../composer/drafts'
import { bottom, nearBottom, updateScroll } from './scroll'
import { $, el } from '../ui'

const conversation = $('#conversation')
const transcript = $('#transcript')
const sending = $('#sending')

export function showConversation() {
  const { sending: request, message: { session } } = currentDraft()
  sending.hidden = !request || !!document.getElementById('m-' + request)
  conversation.hidden = sending.hidden && !transcript.childElementCount && !$('#timeline').childElementCount
  $('#empty').hidden = !conversation.hidden || !!session
}

export function renderSending() {
  if (sending.hidden && !currentDraft().sending) return
  const starting = sending.hidden
  showConversation()
  if (starting && !sending.hidden && $('#jump').hidden) bottom()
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
