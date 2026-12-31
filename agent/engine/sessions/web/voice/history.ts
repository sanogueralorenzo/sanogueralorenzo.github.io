import { button, dialog, el, nestedSheet } from '../ui'
import { native, rememberNative } from '../native'

type Entry = { at: number; text: string }
let entries: Entry[] | undefined = !native && localStorage.historyEnabled ? [] : undefined

if (!native) window.addEventListener('storage', event => {
  if (event.key === 'historyEnabled' || event.key === null) {
    entries = localStorage.historyEnabled ? [] : undefined
    if (dialog.querySelector('.transcription')) dialog.close()
  }
})

export function rememberTranscript(text: string) {
  if (native) return rememberNative(text)
  if (entries) entries = [{ at: Date.now(), text }, ...entries.slice(0, 49)]
}

export function voiceHistory(back: () => void) {
  const show = () => voiceHistory(back)
  const saved = entries
  nestedSheet('Transcription history', back,
    el('p', '', 'Keep up to 50 transcripts in memory until you refresh or close this tab. Only this preference survives a refresh.'),
    button(saved ? 'Turn off and delete' : 'Turn on history', () => {
      if (saved) localStorage.removeItem('historyEnabled')
      else localStorage.historyEnabled = '1'
      entries = saved ? undefined : []
      show()
    }),
    ...(saved?.length ? [
      button('Clear history', () => { entries = []; show() }),
      ...saved.flatMap(({ at, text }) => [
        el('h3', 'defaults-heading', new Date(at).toLocaleString()),
        el('p', 'transcription', text),
      ]),
    ] : []),
  )
}
