import { randomUUID } from 'node:crypto'

export function canStop(run) {
  return !!run?.busy && !!run.stop
}

export function snapshot(run) {
  const { id, question, steers, answer, busy, stopped, error, approvals } = run
  const prompt = approvals?.[0]
  return { id, question, steers: steers?.slice(), answer, busy, stopped, error, queue: busy || stopped ? run.queue : undefined, approval: prompt?.text, approvalId: prompt?.id, canStop: canStop(run) }
}

export function notification(run) {
  const approval = run.approvals?.[0]
  const error = run.error?.trim()
  const outcome = approval ? 'approval' : error ? 'error' : 'finished'
  const text = approval?.text ?? (error || run.answer?.trim() || run.question)
  return { event: approval?.id ?? run.id, outcome, preview: text.slice(0, 420).toWellFormed() }
}

export function liveTurn(session, question, request, notify, onLost) {
  let part
  const run = {
    id: request, question, steers: [], cwd: session.cwd, busy: true, local: true, approvals: [], answer: '',
    prompt(text) {
      run.question = text
      notify(run)
    },
    write(item, text, replace) {
      if (!run.busy) return
      if (part !== item || replace) run.answer = ''
      part = item
      run.answer += text
      notify(run)
    },
    ask(text, reply) {
      run.approvals.push({ id: randomUUID(), text, reply })
      session.waiting = true
      notify(run, true)
    },
    approve(id, allow) {
      if (!run.approvals.length || run.approvals[0].id !== id) throw Error('This approval is no longer available.')
      run.approvals.shift().reply(allow === true)
      session.waiting = run.approvals.length > 0
      notify(run, true)
    },
    finish(error = '', stopped = false) {
      if (!run.busy) return
      run.busy = session.busy = session.waiting = false
      run.error = error
      run.stopped = stopped
      if (stopped) run.queue = undefined
      run.approvals = []
      run.stop = null
      session.updated = Date.now()
      notify(run, true)
    },
    lost() {
      run.finish('Codex disconnected. Reconnecting…')
      onLost()
    }
  }
  session.busy = true
  session.waiting = false
  session.updated = Date.now()
  notify(run, true)
  return run
}
