import { execFile, execFileSync } from 'node:child_process'
import { X509Certificate } from 'node:crypto'
import { existsSync, readFileSync } from 'node:fs'
import { createServer } from 'node:https'
import { homedir, networkInterfaces } from 'node:os'
import { join } from 'node:path'
import { promisify } from 'node:util'

const run = promisify(execFile)
const tailnetIP = ip => /^100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.\d+\.\d+$/.test(ip)

export function serveTailnet(serve) {
  let server
  let lastError
  function report(message) {
    if (message !== lastError) console.error(message)
    lastError = message
  }
  async function listen(starting = false) {
    try {
      const local = Object.values(networkInterfaces()).flat().map(entry => entry.address).filter(tailnetIP)
      if (server && local.includes(server.address()?.address)) return
      if (server) {
        server.close()
        server.closeAllConnections()
        server = undefined
      }
      if (!starting && !local.length) return report('Waiting for Tailscale')
      const { ip, tls } = await tailnet(starting)
      server = createServer(tls(), serve)
      server.on('error', error => {
        report(error.message)
        server = undefined
      })
      server.listen(4189, ip, () => {
        lastError = undefined
        console.log('Private HTTPS ready on Tailscale')
      })
    } catch (error) {
      report(error.message)
    } finally {
      setTimeout(listen, 5000).unref()
    }
  }
  listen(true)
}

export async function tailnet(starting = false) {
  const { stdout } = await run('tailscale', ['status', '--json', '--peers=false'], { timeout: 3000 })
  const status = JSON.parse(stdout)
  if (starting && status.BackendState === 'Stopped') {
    await run('tailscale', ['up'], { timeout: 10000 })
    return tailnet()
  }
  const ip = status.TailscaleIPs?.find(tailnetIP)
  if (status.BackendState !== 'Running' || !ip) throw Error('Connect to Tailscale first.')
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
