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
  const options = ['req', '-x509', '-newkey', 'ec', '-pkeyopt', 'ec_paramgen_curve:prime256v1', '-nodes']
  if (!existsSync(cert)) {
    execFileSync('openssl', [...options, '-days', '365', '-subj', '/CN=Agent Remote',
      '-addext', 'basicConstraints=critical,CA:TRUE', '-keyout', key, '-out', cert], { stdio: 'ignore' })
  }
  const authority = new X509Certificate(readFileSync(cert))
  if (Date.parse(authority.validTo) <= Date.now()) throw Error('Renew ' + cert + ' and pair again.')
  function tls() {
    const pem = execFileSync('openssl', [...options, '-CA', cert, '-CAkey', key, '-days', '365',
      '-subj', '/CN=Agent Remote Host', '-addext', 'subjectAltName=IP:' + ip,
      '-addext', 'basicConstraints=critical,CA:FALSE', '-addext', 'extendedKeyUsage=serverAuth',
      '-keyout', '-', '-out', '-'], { stdio: ['ignore', 'pipe', 'ignore'] })
    const start = pem.indexOf('-----BEGIN CERTIFICATE-----')
    return { key: pem.subarray(0, start), cert: pem.subarray(start) }
  }
  return { ip, tls, pin: authority.raw.toString('base64url') }
}
