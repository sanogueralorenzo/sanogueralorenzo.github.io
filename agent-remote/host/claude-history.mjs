import { getSessionMessages, listSessions } from '@anthropic-ai/claude-agent-sdk'

async function list() {
  const sessions = await listSessions()
  return sessions.filter(s => s.cwd && !s.archived).map(s => ({
    id: s.sessionId, title: s.customTitle || s.summary || s.firstPrompt || 'Untitled session',
    updated: s.lastModified, cwd: s.cwd, busy: false, pinned: s.tag?.toLowerCase() === 'pinned'
  }))
}

function text(message) {
  const content = message?.message?.content
  return typeof content === 'string' ? content : content?.filter(i => i.type === 'text').map(i => i.text).join('\n') || ''
}

async function read(id) {
  const messages = await getSessionMessages(id)
  const index = messages.findLastIndex(m => m.type === 'user' && text(m))
  if (index < 0) return null
  const reply = messages.slice(index + 1).findLast(m => m.type === 'assistant' && text(m))
  return { id: messages[index].uuid, question: text(messages[index]), answer: text(reply) }
}

export function history(id) {
  return id ? read(id) : list()
}

if (import.meta.main) process.stdout.write(JSON.stringify(await history(process.argv[2])))
