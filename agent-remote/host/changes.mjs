import { watch } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { homes } from './config.mjs'

export function watchHistory(changed) {
  const watchers = []
  function listen(path, recursive, handle) {
    try {
      const watcher = watch(path, { recursive }, (_, file) => {
        if (file) handle(file)
      })
      watcher.on('error', () => watcher.close())
      watchers.push(watcher)
    } catch (error) {
      if (error.code !== 'ENOENT') console.error('History watch unavailable:', error.code)
    }
  }
  for (const [name, home] of homes) {
    const codex = name.startsWith('codex')
    const root = home || join(homedir(), codex ? '.codex' : '.claude')
    if (codex) listen(root, false, file => {
      if (file === '.codex-global-state.json' || file === 'session_index.jsonl') changed(name)
    })
    listen(join(root, codex ? 'sessions' : 'projects'), true, file => {
      const id = file.match(/([a-f0-9-]{36})\.jsonl$/)?.[1]
      if (id) changed(name + ':' + id)
    })
  }
  return () => watchers.forEach(watcher => watcher.close())
}
