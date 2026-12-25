const shell = [
  '/',
  '/app.js',
  '/app.css',
  '/manifest.webmanifest',
  '/serif.ttf',
  '/icon.svg',
  '/180.png',
  '/192.png',
  '/512.png',
]
const version = 'agent-10'
self.addEventListener('install', (e) =>
  e.waitUntil(
    caches
      .open(version)
      .then((c) => c.addAll(shell))
      .then(() => self.skipWaiting()),
  ),
)
self.addEventListener('activate', (e) =>
  e.waitUntil(
    (async () => {
      for (const key of await caches.keys())
        if (key.startsWith('agent-') && key !== version) await caches.delete(key)
      await self.clients.claim()
    })(),
  ),
)
self.addEventListener('fetch', (e) => {
  const req = e.request,
    u = new URL(req.url)
  if (u.origin !== self.location.origin) return
  if (req.method === 'POST' && u.pathname === '/share') {
    e.respondWith(
      (async () => {
        const data = await req.formData()
        const id = crypto.randomUUID()
        await (await caches.open('sharing')).put('/share/' + id, new Response(data))
        return Response.redirect(self.location.origin + '/?share=' + id, 303)
      })(),
    )
  } else if (req.method === 'GET' && shell.includes(u.pathname)) {
    e.respondWith(fetch(req).catch(() => caches.match(u.pathname)))
  }
})
