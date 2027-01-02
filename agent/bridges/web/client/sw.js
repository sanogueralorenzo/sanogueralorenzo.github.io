const shares = new Map()
self.addEventListener('install', e => e.waitUntil(self.skipWaiting()))
self.addEventListener('activate', e => e.waitUntil((async () => {
  for (const key of await caches.keys()) {
    if (key.startsWith('agent-') || key === 'draft' || key === 'sharing') await caches.delete(key)
  }
  await self.clients.claim()
})()))
self.addEventListener('fetch', e => {
  const req = e.request
  const url = new URL(req.url)
  if (url.origin !== self.location.origin) return
  if (req.method === 'POST' && url.pathname === '/share') {
    e.respondWith((async () => {
      const data = await req.formData()
      const id = crypto.randomUUID()
      if (shares.size >= 4) shares.delete(shares.keys().next().value)
      shares.set(id, data)
      setTimeout(() => shares.delete(id), 60000)
      return Response.redirect(self.location.origin + '/?share=' + id, 303)
    })())
  } else if (req.method === 'GET' && url.pathname.startsWith('/share/')) {
    const id = url.pathname.slice('/share/'.length)
    const data = shares.get(id)
    shares.delete(id)
    e.respondWith(new Response(data, { status: data ? 200 : 410, headers: { 'Cache-Control': 'no-store' } }))
  }
})
let lastReceivedAt = 0
async function showAlert({ status, title, id, session }) {
  const receivedAt = Math.max(Date.now(), lastReceivedAt + 1)
  lastReceivedAt = receivedAt
  await self.registration.showNotification('Agent · ' + status, {
    body: title,
    icon: '/192.png',
    tag: session,
    data: { message: id, session, receivedAt },
  })
  if (!self.registration.getNotifications) return
  const alerts = await self.registration.getNotifications({ tag: session }).catch(() => [])
  for (const alert of alerts) {
    if (alert.data?.session === session && alert.data.receivedAt < receivedAt) alert.close()
  }
}
self.addEventListener('push', (event) => {
  event.waitUntil(showAlert(event.data.json()))
})
self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const { message, session } = event.notification.data
  event.waitUntil(
    (async () => {
      const windows = await self.clients.matchAll({ type: 'window' })
      if (windows.length) {
        const client = await windows[0].focus()
        client.postMessage({ message, session })
      } else await self.clients.openWindow('/?session=' + encodeURIComponent(session))
    })(),
  )
})
