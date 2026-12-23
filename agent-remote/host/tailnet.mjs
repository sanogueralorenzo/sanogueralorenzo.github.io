import { execFileSync } from 'node:child_process'
import { X509Certificate } from 'node:crypto'
import { existsSync, readFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'

export function tailnet() {
  const ip = execFileSync('tailscale', ['ip', '-4'], { encoding: 'utf8' }).trim()
  if (!/^100\.\d+\.\d+\.\d+$/.test(ip) || +ip.split('.')[1] < 64 || +ip.split('.')[1] > 127)
    throw Error('Connect to Tailscale first.')
  const key = join(homedir(), '.agent-remote', ip + '.key')
  const cert = key + '.crt'
  if (!existsSync(cert)) {
    execFileSync('openssl', ['req', '-x509', '-newkey', 'ec', '-pkeyopt', 'ec_paramgen_curve:prime256v1',
      '-nodes', '-days', '365', '-subj', '/CN=Agent Remote', '-addext', 'subjectAltName=IP:' + ip,
      '-keyout', key, '-out', cert], { stdio: 'ignore' })
  }
  const tls = { key: readFileSync(key), cert: readFileSync(cert) }
  const certificate = new X509Certificate(tls.cert)
  if (Date.parse(certificate.validTo) <= Date.now()) throw Error('Renew ' + cert + ' and pair again.')
  return { ip, tls, pin: certificate.raw.toString('base64url') }
}
