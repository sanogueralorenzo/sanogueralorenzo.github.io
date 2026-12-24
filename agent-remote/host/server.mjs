import { createServer } from 'node:http'
import { serveTailnet } from './tailnet.mjs'
import { readFile } from 'node:fs/promises'
import { extname } from 'node:path'
import { allowed, pair, revoke } from './access.mjs'
import { mediaMB } from './sharing.mjs'
import { handle, dictate, updates } from './sessions.mjs'

const web = new URL('../shared/build/dist/wasmJs/productionExecutable/', import.meta.url)
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript',
  '.wasm': 'application/wasm', '.woff2': 'font/woff2', '.ttf': 'font/ttf', '.svg': 'image/svg+xml', '.xml': 'application/xml' }

async function body(req, limit) {
  const chunks = []
  let bytes = 0
  for await (const chunk of req) {
    bytes += chunk.length
    if (bytes > limit) throw Error('Request too large.')
    chunks.push(chunk)
  }
  return Buffer.concat(chunks)
}

export async function serve(req, res, onStream) {
  const reply = (status, obj) => {
    res.writeHead(status, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' })
    res.end(JSON.stringify(obj))
  }
  res.setHeader('X-Content-Type-Options', 'nosniff')
  res.setHeader('X-Frame-Options', 'DENY')
  res.setHeader('Referrer-Policy', 'no-referrer')
  try {
    const path = req.url.split('?')[0]
    if (req.method === 'GET') {
      const name = path === '/' ? 'index.html' : path.slice(1)
      if (!/^(?:composeResources\/remote\.resources\/(?:font|drawable)\/)?[a-zA-Z0-9._-]+$/.test(name) || !types[extname(name)]) return reply(404, {})
      const file = await readFile(new URL(name, web)).catch(() => null)
      if (!file) return reply(404, { error: 'Build the web app first.' })
      res.writeHead(200, { 'Content-Type': types[extname(name)], 'Cache-Control': 'no-cache' })
      return res.end(file)
    }
    if (req.method !== 'POST' || !['/api', '/dictate'].includes(path)) return reply(404, {})
    const origin = req.headers.origin
    const port = req.socket.localPort
    if (origin && !['https://' + req.headers.host, 'http://127.0.0.1:' + port, 'http://localhost:' + port].includes(origin))
      return reply(403, {})
    const token = req.headers.authorization?.match(/^Bearer ([\w-]+)$/)?.[1]
    if (path === '/dictate') {
      if (!allowed(token)) return reply(401, {})
      const bytes = await body(req, 12 * 1024 * 1024)
      const text = await dictate(bytes, req.headers['content-type']?.split(';')[0])
      return reply(200, { text })
    }
    if (req.headers['content-type']?.split(';')[0] !== 'application/json') return reply(415, {})
    const paired = allowed(token)
    const limit = paired ? (mediaMB * 4 / 3 + 1) * 1024 * 1024 : 16384
    const input = JSON.parse((await body(req, limit)).toString())
    if (input.action === 'pair') {
      const device = typeof input.code === 'string' && pair(input.code)
      return device ? reply(200, { token: device }) : reply(401, { error: 'Link expired or already used. Create a new link.' })
    }
    if (!allowed(token)) return reply(401, { error: 'Pair this device again.' })
    if (input.action === 'disconnect') {
      revoke(token)
      return reply(200, {})
    }
    if (input.action === 'watch' || input.action === 'attention') {
      onStream?.(res)
      for await (const update of updates(input, res)) {
        if (res.destroyed) return
        if (!allowed(token)) return res.end()
        if (!res.headersSent) res.writeHead(200, { 'Content-Type': 'application/x-ndjson', 'Cache-Control': 'no-store' })
        await new Promise(resolve => res.write(update ? JSON.stringify(update) + '\n' : '\n', resolve))
      }
      return res.end()
    }
    const data = await handle(input, res)
    if (!res.destroyed) allowed(token) ? reply(200, data) : reply(401, {})
  } catch (e) {
    if (res.headersSent) return res.destroy()
    if (!res.destroyed) reply(e.status === 404 ? 404 : 400, { error: e.message.slice(0, 350) })
  }
}

if (import.meta.main) {
  if (process.argv.includes('--tailscale')) serveTailnet(serve)
  createServer(serve).listen(4188, '127.0.0.1', () => console.log('Agent Remote listening at http://127.0.0.1:4188'))
}
