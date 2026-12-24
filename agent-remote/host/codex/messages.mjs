export function messageText(parts) {
  return parts.map(part => part.text).filter(Boolean).join(' ') || '[Attachment]'
}

export function userInput(text, image) {
  const prompt = { type: 'text', text, text_elements: [] }
  return image ? [prompt, { type: 'image', url: image }] : [prompt]
}

export function codexQueue(request) {
  async function queue(threadId, text, requestId, image) {
    await request('thread/queue/add', { threadId, clientUserMessageId: 'remote-queue-' + requestId,
      input: userInput(text, image) })
  }

  async function* submissions(threadId) {
    let cursor
    do {
      const page = await request('thread/queue/list', { threadId, cursor })
      yield* page.data
      cursor = page.nextCursor
    } while (cursor)
  }

  function queuedMessage(item) {
    const parts = item.input.filter(part => part.type === 'text')
    const editable = parts.length === 1 && !parts[0].text_elements?.length
    const text = messageText(item.input).split('\nShared file: ')[0]
    return { id: item.id, text, editable }
  }

  async function queued(threadId) {
    const messages = []
    for await (const item of submissions(threadId)) messages.push(queuedMessage(item))
    return messages
  }

  async function steer(threadId, turn, item) {
    const submission = { threadId, input: item.input, clientUserMessageId: item.clientUserMessageId,
      responsesapiClientMetadata: item.responsesapiClientMetadata }
    try {
      await request('turn/steer', { ...submission, expectedTurnId: turn })
    } catch (error) {
      if (error.code == null) throw Error('Could not confirm steering. Check the conversation before retrying.')
      await request('thread/queue/add', submission)
        .catch(() => { throw Error('Could not steer or restore the queued message. Check the conversation.') })
      throw Error('Could not steer. The message was returned to the queue.')
    }
  }

  async function changeQueue(threadId, { action, queuedId, turn, text, expectedText }) {
    for await (const item of submissions(threadId)) {
      if (item.id !== queuedId) continue
      const message = queuedMessage(item)
      if (message.text !== expectedText) throw Error('That queued message changed. Review it and try again.')
      const params = { threadId, queuedSubmissionId: queuedId }
      if (action === 'editQueued') {
        if (!message.editable || !text?.trim() || text.length > 32000) throw Error('Cannot save this message.')
        const input = item.input.map(part => part.type === 'text'
          ? { ...part, text: text.trim() + part.text.slice(message.text.length) }
          : part)
        await request('thread/queue/update', { ...params, input })
        return
      }
      const { deleted } = await request('thread/queue/delete', params)
      if (!deleted) break
      if (action === 'removeQueued') return
      await steer(threadId, turn, item)
      return message.text
    }
    throw Error('That message is no longer queued.')
  }

  return { queue, queued, changeQueue }
}
