import { basename } from 'node:path'
import { search } from './codex.mjs'

const filler = new Set(('the and for are can you could would please let lets want need about from that this with where what ' +
  'were have has was our your its how into work working continue resume open find pick back again thread session ' +
  'conversation codex just last make change fix update check start help').split(' '))

function words(text) {
  return text.toLowerCase().match(/[\p{L}\p{N}]+/gu)?.filter(w => w.length >= 3 && !filler.has(w)) ?? []
}

export async function route(text, recent, provider) {
  if (/^(?:start (?:a )?)?(?:new|fresh) (?:thread|session|conversation)\b/i.test(text)) return
  if (/^(?:(?:please|continue|open|resume|the|my|in|on|with)\s+)*(?:last|latest|most recent) (?:thread|session|conversation)\b/i.test(text)) {
    return recent.sort((a, b) => b.updated - a.updated)[0]
  }
  const query = words(text)
  const terms = [...new Set(query)].slice(0, 6)
  if (terms.length < 2) return
  const phrases = [...new Set(query.slice(1, 6).map((word, i) => query[i] + ' ' + word))]
  const candidates = new Map(recent.map(session => [session.key, { session, hits: 0 }]))
  if (provider === 'codex') {
    await Promise.all(phrases.map(async phrase => {
      for (const session of await search(phrase)) {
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
    ranked.push({ session, score: hits * 3 + named + (exact ? 4 : 0) })
  }
  ranked.sort((a, b) => b.score - a.score)
  const [best, next] = ranked
  if (best && (!next || best.score >= next.score + 2)) return best.session
}
