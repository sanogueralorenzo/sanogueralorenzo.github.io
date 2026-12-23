import { randomUUID } from 'node:crypto'
import { mkdir, readdir, stat, unlink, writeFile } from 'node:fs/promises'
import { homedir } from 'node:os'
import { join } from 'node:path'

const directory = join(homedir(), '.agent-remote', 'shared')
const day = 24 * 60 * 60 * 1000
const media = new Map([
  ['audio/mpeg', 'mp3'], ['audio/mp4', 'm4a'], ['audio/wav', 'wav'], ['audio/ogg', 'ogg'],
  ['audio/aac', 'aac'], ['audio/flac', 'flac'], ['audio/opus', 'opus'], ['audio/webm', 'webm'],
  ['video/mp4', 'mp4'], ['video/quicktime', 'mov'], ['video/webm', 'webm'],
  ['video/3gpp', '3gp'], ['video/x-matroska', 'mkv']
])
const extensions = new Set(['pdf', 'docx', 'txt', ...media.values()])
export const mediaMB = 24

async function expire() {
  for (const file of await readdir(directory).catch(() => [])) {
    const match = file.match(/^[0-9a-f-]{36}\.([a-z0-9]+)$/)
    if (!match || !extensions.has(match[1])) continue
    const path = join(directory, file)
    const info = await stat(path).catch(() => null)
    if (info && Date.now() - info.mtimeMs > day) await unlink(path).catch(() => {})
  }
}

expire()
setInterval(expire, 3600000).unref()

export async function attach(shared) {
  const { name, type, data } = shared
  if (!name?.trim() || name.length > 32000) throw Error('Share up to 32,000 characters.')
  if (!type && !data) return { text: name }
  const bytes = Buffer.from(data || '', 'base64')
  const limit = media.has(type) ? mediaMB : 6
  if (!bytes.length || bytes.length > limit * 1024 * 1024) throw Error('Share a file up to ' + limit + ' MB.')
  if (['image/png', 'image/jpeg', 'image/webp'].includes(type)) {
    return { text: name, image: 'data:' + type + ';base64,' + bytes.toString('base64') }
  }
  let extension
  if (type === 'application/pdf') extension = 'pdf'
  else if (type === 'application/vnd.openxmlformats-officedocument.wordprocessingml.document') extension = 'docx'
  else if (type.startsWith('text/')) extension = 'txt'
  else if (media.has(type)) extension = media.get(type)
  else throw Error('Share a supported image, audio, video, PDF, DOCX or text file.')
  await mkdir(directory, { recursive: true, mode: 0o700 })
  const path = join(directory, randomUUID() + '.' + extension)
  await writeFile(path, bytes, { flag: 'wx', mode: 0o600 })
  return { text: name + '\nShared file: ' + path }
}
