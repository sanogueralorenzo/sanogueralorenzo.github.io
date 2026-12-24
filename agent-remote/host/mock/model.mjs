import { randomUUID } from 'node:crypto'

export function response(res, input, update) {
  const id = randomUUID()
  const message = { type: 'message', id: 'msg_' + id, role: 'assistant', content: [] }
  const last = input.findLast(item => item.role === 'user' || item.type === 'function_call_output')
  const prompt = last?.type === 'function_call_output' ? 'Tool result · ' + last.output
    : last?.content?.map(part => part.text).filter(Boolean).join(' ') || 'Attachment'
  const state = { id, prompt: prompt.slice(0, 240), status: 'Waiting', text: '' }
  let sequence = 0
  let timer
  let words = []
  let interval
  let autoFinish

  function emit(type, data) {
    const event = { type, sequence_number: sequence++, ...data }
    res.write('event: ' + type + '\ndata: ' + JSON.stringify(event) + '\n\n')
  }

  function append(delta) {
    if (!state.text) {
      emit('response.output_item.added', { output_index: 0, item: message })
      emit('response.content_part.added', { output_index: 0, content_index: 0, item_id: message.id,
        part: { type: 'output_text', text: '', annotations: [] } })
    }
    state.text += delta
    emit('response.output_text.delta', { output_index: 0, content_index: 0, item_id: message.id, delta })
  }

  function finish(action, tool) {
    clearTimeout(timer)
    if (action === 'finish' && words.length) append(words.join(''))
    const output = []
    if (state.text) {
      const part = { type: 'output_text', text: state.text, annotations: [] }
      message.content.push(part)
      emit('response.output_text.done', { output_index: 0, content_index: 0, item_id: message.id, text: state.text })
      emit('response.content_part.done', { output_index: 0, content_index: 0, item_id: message.id, part })
      emit('response.output_item.done', { output_index: 0, item: message })
      output.push(message)
    }
    if (tool) {
      const item = { type: 'function_call', id: 'fc_' + id, call_id: 'call_' + id,
        namespace: tool.namespace, name: tool.name, arguments: JSON.stringify(tool.args) }
      emit('response.output_item.added', { output_index: output.length, item })
      emit('response.output_item.done', { output_index: output.length, item })
      output.push(item)
    }
    const error = action === 'fail' ? { code: 'invalid_prompt', message: 'Mock model failure' } : undefined
    const status = error ? 'failed' : 'completed'
    emit('response.' + status, { response: { id, status, output, error } })
    res.end()
  }

  function tick() {
    append(words.shift())
    if (!words.length && autoFinish) return finish('finish')
    state.status = words.length ? 'Streaming' : 'Waiting'
    if (words.length) timer = setTimeout(tick, interval)
    update()
  }

  function control({ action, text, pace, delay, complete, objective }) {
    if (action === 'createGoal') {
      if (!objective?.trim() || objective.length > 4000) throw Error('Enter an objective up to 4,000 characters.')
      finish(action, { namespace: 'goals', name: 'create_goal', args: { objective: objective.trim() } })
    } else if (action === 'completeGoal') {
      finish(action, { namespace: 'goals', name: 'update_goal', args: { status: 'complete' } })
    } else if (action === 'approve') {
      finish(action, { name: 'exec_command', args: { cmd: 'node --version' } })
    } else if (action === 'finish' || action === 'fail') {
      finish(action)
    } else if (action === 'pause' && ['Streaming', 'Delayed'].includes(state.status)) {
      clearTimeout(timer)
      state.status = 'Paused'
    } else if (action === 'resume' && state.status === 'Paused') {
      tick()
    } else if (action === 'stream' && state.status === 'Waiting') {
      if (!text?.trim() || !Number.isInteger(pace) || pace < 20 || pace > 10000 ||
          !Number.isInteger(delay) || delay < 0 || delay > 300000) throw Error('Check the text and timing values.')
      words = ((state.text ? ' ' : '') + text.trim()).match(/\s*\S+/g)
      interval = pace
      autoFinish = complete
      state.status = delay ? 'Delayed' : 'Streaming'
      timer = setTimeout(tick, delay)
    } else throw Error('That action is no longer available.')
  }

  res.writeHead(200, { 'Content-Type': 'text/event-stream', 'Cache-Control': 'no-store' })
  res.on('close', () => clearTimeout(timer))
  emit('response.created', { response: { id, status: 'in_progress', output: [] } })
  return { state, control }
}
