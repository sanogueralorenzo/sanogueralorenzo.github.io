import { randomUUID } from 'node:crypto'

export function snapshot(run) {
  const { id, question, steers, answer, busy, stopped, error, approvals } = run
  const prompt = approvals?.[0]
  return { id, question, steers: steers?.slice(), answer, busy, stopped, error, queued: busy && run.queued, approval: prompt?.text, approvalId: prompt?.id, canStop: !!run.stop && busy }
}

export function liveTurn(session, question, request, notify, onLost) {
  let part
  const run = {
    id: request, question, steers: [], cwd: session.cwd, busy: true, local: true, approvals: [], answer: '',
    prompt(text) {
      run.question = text
      notify()
    },
    write(item, text, replace) {
      if (!run.busy) return
      if (part !== item || replace) run.answer = ''
      part = item
      run.answer += text
      notify()
    },
    ask(text, reply) {
      run.approvals.push({ id: randomUUID(), text, reply })
      session.waiting = true
      notify(true)
    },
    approve(id, allow) {
      if (!run.approvals.length || run.approvals[0].id !== id) throw Error('This approval is no longer available.')
      run.approvals.shift().reply(allow === true)
      session.waiting = run.approvals.length > 0
      notify(true)
    },
    finish(error = '', stopped = false) {
      if (!run.busy) return
      run.busy = session.busy = session.waiting = false
      run.error = error
      run.stopped = stopped
      run.approvals = []
      run.stop = null
      session.updated = Date.now()
      notify(true)
    },
    lost() {
      run.finish('Codex disconnected. Reconnecting…')
      onLost()
    }
  }
  session.busy = true
  session.waiting = false
  session.updated = Date.now()
  notify(true)
  return run
}
