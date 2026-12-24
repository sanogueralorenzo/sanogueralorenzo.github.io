import { tailnet } from './tailnet.mjs'
import qr from 'qrcode-terminal'
import { invite, revoke } from './access.mjs'

const address = process.argv[2] || 'http://127.0.0.1:4188'
if (address === 'revoke') {
  revoke()
  console.log('All devices disconnected.')
} else if (address === '--tailscale') {
  const { ip, pin } = await tailnet()
  console.log('https://' + ip + ':4189/#' + invite() + '.' + pin)
} else {
  const url = new URL(address)
  if (url.protocol !== 'https:' && url.origin !== 'http://127.0.0.1:4188') throw Error('Use HTTPS for remote connections.')
  const link = url.origin + '/#' + invite()
  qr.generate(link, { small: true })
  console.log('Open on the web or paste into Agent Remote. Single use, expires in five minutes.\n' + link)
}
