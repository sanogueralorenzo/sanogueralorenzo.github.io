const waiters = new Set()
let revision = Date.now()
export let directoryVersion = revision
let scheduled
const batchMs = 120

export function notify(run, recents = false) {
  revision++
  if (run) run.version = revision
  if (recents) directoryVersion = revision
  if (waiters.size && !scheduled) scheduled = setTimeout(() => {
    scheduled = null
    for (const wake of waiters) wake()
  }, batchMs)
}

function wait(res, ready) {
  return new Promise(resolve => {
    function wake() {
      if (ready()) finish()
    }
    function finish() {
      clearTimeout(timer)
      waiters.delete(wake)
      res.off('close', finish)
      resolve()
    }
    const timer = setTimeout(finish, 45000)
    waiters.add(wake)
    res.on('close', finish)
  })
}

export async function* changes(response, ready) {
  while (!response.destroyed && !ready()) {
    await wait(response, ready)
    if (!response.destroyed && !ready()) yield null
  }
}

export function turnUpdate(previous, turn, goal) {
  const last = previous?.turn
  const append = !!turn && last?.id === turn.id && last.queue === turn.queue &&
    previous.goal === goal && turn.answer.startsWith(last.answer)
  if (!append) return { turn, goal, append }
  return { turn: { ...turn, queue: undefined, answer: turn.answer.slice(last.answer.length) }, append }
}
