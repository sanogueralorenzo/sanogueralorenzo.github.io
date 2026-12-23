import { randomUUID } from 'node:crypto'
import { mkdir, readdir, stat, unlink, writeFile } from 'node:fs/promises'
import { homedir } from 'node:os'
import { join } from 'node:path'

const directory = join(homedir(), '.agent-remote', 'shared')
const day = 24 * 60 * 60 * 1000

async function expire() {
  for (const file of await readdir(directory).catch(() => [])) {
    if (!/^[0-9a-f-]{36}\.(pdf|docx|txt)$/.test(file)) continue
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
  if (!bytes.length || bytes.length > 6 * 1024 * 1024) throw Error('Share a file up to 6 MB.')
  if (['image/png', 'image/jpeg', 'image/webp'].includes(type)) {
    return { text: name, image: 'data:' + type + ';base64,' + bytes.toString('base64') }
  }
  let extension
  if (type === 'application/pdf') extension = 'pdf'
  else if (type === 'application/vnd.openxmlformats-officedocument.wordprocessingml.document') extension = 'docx'
  else if (type.startsWith('text/')) extension = 'txt'
  else throw Error('Share a PNG, JPEG, WebP, PDF, DOCX or text file.')
  await mkdir(directory, { recursive: true, mode: 0o700 })
  const path = join(directory, randomUUID() + '.' + extension)
  await writeFile(path, bytes, { flag: 'wx', mode: 0o600 })
  return { text: name + '\nShared file: ' + path }
}
