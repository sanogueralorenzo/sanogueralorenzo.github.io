import { createHash, randomBytes } from 'node:crypto'
import { existsSync, mkdirSync, readFileSync, writeFileSync, unlinkSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'

const directory = join(homedir(), '.agent-remote')
mkdirSync(directory, { mode: 0o700, recursive: true })
const invitation = join(directory, 'invitation')
const devices = join(directory, 'devices')
const digest = value => createHash('sha256').update(value).digest('hex')
const write = (file, data) => writeFileSync(file, JSON.stringify(data), { mode: 0o600 })
const known = () => existsSync(devices) ? JSON.parse(readFileSync(devices, 'utf8')) : {}

export function invite() {
  const code = randomBytes(12).toString('base64url')
  write(invitation, { hash: digest(code), expires: Date.now() + 300000 })
  return code
}

export function pair(code) {
  if (!code || !existsSync(invitation)) return
  const { hash, expires } = JSON.parse(readFileSync(invitation, 'utf8'))
  if (Date.now() > expires || digest(code) !== hash) return
  unlinkSync(invitation)
  const token = randomBytes(32).toString('base64url')
  write(devices, { ...known(), [digest(token)]: Date.now() })
  return token
}

export const allowed = token => !!token && !!known()[digest(token)]

export function revoke(token) {
  const entries = known()
  if (token) delete entries[digest(token)]
  else if (existsSync(invitation)) unlinkSync(invitation)
  write(devices, token ? entries : {})
}
