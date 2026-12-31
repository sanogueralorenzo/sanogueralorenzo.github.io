import { button, el, nestedSheet, toast } from '../ui'
import { native, rememberNative } from '../native'

type Entry = { at: number; text: string }
const key = 'voice-history'

function entries(): Entry[] | null {
  return JSON.parse(localStorage.getItem(key) || 'null')
}

export function rememberTranscript(text: string) {
  try {
    if (native) return rememberNative(text)
    const previous = entries()
    if (previous) localStorage.setItem(key, JSON.stringify([{ at: Date.now(), text }, ...previous.slice(0, 49)]))
  } catch {
    toast('Could not save to transcription history.')
  }
}

export function voiceHistory(back: () => void) {
  const show = () => voiceHistory(back)
  const saved = entries()
  nestedSheet('Transcription history', back,
    el('p', '', 'Keep the last 50 transcripts in this browser only. Turning history off deletes them. No audio is saved.'),
    button(saved ? 'Turn off and delete' : 'Turn on history', () => {
      if (saved) localStorage.removeItem(key)
      else localStorage.setItem(key, '[]')
      show()
    }),
    ...(saved?.length ? [
      button('Clear history', () => { localStorage.setItem(key, '[]'); show() }),
      ...saved.flatMap(({ at, text }) => [
        el('h3', 'defaults-heading', new Date(at).toLocaleString()),
        el('p', 'transcription', text),
      ]),
    ] : []),
  )
}
