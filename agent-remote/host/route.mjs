import { basename } from 'node:path'
import { inProject } from './projects.mjs'

const filler = new Set(('the and for are can you could would please let lets want need about from that this with where what ' +
  'were have has was our your its how into work working continue resume open find pick back again thread session ' +
  'conversation codex just last make change fix update check start help').split(' '))

function words(text) {
  return text.toLowerCase().match(/[\p{L}\p{N}]+/gu)?.filter(w => w.length >= 3 && !filler.has(w)) ?? []
}

export function intent(text) {
  const phrase = text.toLowerCase().replace(/[’']/g, '').replace(/[.?!,]+$/g, '').trim()
  if (/^(?:what (?:are you|is codex) (?:working on|doing)|whats (?:running|in progress|active)|show (?:my )?active (?:work|tasks))(?: right now| now)?$/.test(phrase)) return 'overview'
  if (/^(?:how(?:s| is) (?:it|that|this)(?: going| coming along)?|(?:any|whats the) (?:updates?|progress|status)|(?:is|was) (?:that|it) (?:done|finished)|did (?:it|that) (?:work|finish))$/.test(phrase)) return 'progress'
  if (/^(?:please )?(?:continue|keep going|try again|go ahead|do (?:it|that)|make (?:it|that) .+|(?:explain|show|fix|change|repeat|expand on|revert|undo) (?:it|that)(?: .+)?)$/.test(phrase)) return 'follow'
}

export async function overview(api) {
  const tasks = await api.active()
  if (!tasks.length) return 'Codex is idle.'
  tasks.sort((a, b) => Number(b.waiting) - Number(a.waiting))
  const lines = await Promise.all(tasks.map(async task => {
    const turn = await api.read(task.key.split(':')[1]).catch(() => null)
    const title = (turn?.question || task.title).replace(/\s+/g, ' ').slice(0, 100)
    return (task.waiting ? 'Needs input · ' : 'Working · ') + title
  }))
  return lines.join('\n\n')
}

export async function route(text, recent, api, folder) {
  if (/^(?:start (?:a )?)?(?:new|fresh) (?:thread|session|conversation)\b/i.test(text)) return
  if (/^(?:(?:please|continue|open|resume|the|my|in|on|with)\s+)*(?:last|latest|most recent) (?:thread|session|conversation)\b/i.test(text)) {
    return recent.sort((a, b) => b.updated - a.updated)[0]
  }
  const query = words(text)
  const terms = [...new Set(query)].slice(0, 6)
  if (terms.length < 2) return
  const phrases = [...new Set(query.slice(1, 6).map((word, i) => query[i] + ' ' + word))]
  const candidates = new Map(recent.map(session => [session.key, { session, hits: 0 }]))
  if (api.search) {
    await Promise.all(phrases.map(async phrase => {
      for (const session of await api.search(phrase)) {
        if (!inProject(session, folder)) continue
        if (!candidates.has(session.key)) candidates.set(session.key, { session, hits: 0 })
        candidates.get(session.key).hits++
      }
    }))
  }
  const ranked = []
  for (const { session, hits } of candidates.values()) {
    const title = words(session.title)
    const project = words(basename(session.cwd))
    const named = terms.filter(term => title.includes(term) || project.includes(term)).length
    const phrase = phrases.some(p => title.join(' ').includes(p) || project.join(' ').includes(p))
    if (!hits && !phrase && named < 3) continue
    const exact = title.length >= 2 && (' ' + query.join(' ') + ' ').includes(' ' + title.join(' ') + ' ')
    ranked.push({ session, score: hits * 3 + named + (exact ? 4 : 0), named })
  }
  ranked.sort((a, b) => b.score - a.score)
  const [best, next] = ranked
  if (!best) return
  if (!next || best.score >= next.score + 2) return best.session
  if (next.score >= 4 || (best.named >= 3 && next.named >= 3)) {
    return ranked.filter(item => best.score - item.score < 2).slice(0, 3).map(item => item.session)
  }
}
