import { Bell, BellOff } from 'lucide'
import { api } from './connection'
import { button, el, icon, toast } from './ui'

export function notifications() {
  if (!('Notification' in window && 'PushManager' in window && 'serviceWorker' in navigator)) {
    return el(
      'p',
      '',
      'Notifications require a supported browser. On iPhone or iPad, add Agent to your Home Screen and open it there.',
    )
  }
  let enabled = false
  let publicKey: string
  const toggle = button('Notifications', async () => {
    if (!enabled && (await Notification.requestPermission()) !== 'granted') {
      throw Error('Allow notifications for Agent in your browser settings.')
    }
    const { pushManager } = await navigator.serviceWorker.ready
    const sub = await pushManager.getSubscription()
    if (enabled) {
      await api('subscribe')
      await sub?.unsubscribe()
    } else {
      const subscription =
        sub ||
        (await pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey: Uint8Array.from(
            atob(publicKey.replace(/-/g, '+').replace(/_/g, '/')),
            (c) => c.charCodeAt(0),
          ),
        }))
      await api('subscribe', { subscription })
    }
    show(!enabled)
  })
  function show(value: boolean) {
    enabled = value
    const name = enabled ? 'Turn off notifications' : 'Notify me about results and approvals'
    icon(toggle, name, enabled ? BellOff : Bell)
    toggle.append(name)
    toggle.disabled = false
  }
  toggle.disabled = true
  void Promise.all([
    api('notifications'),
    Notification.permission === 'granted'
      ? navigator.serviceWorker.ready.then((r) => r.pushManager.getSubscription())
      : null,
  ])
    .then(([settings, sub]) => {
      publicKey = settings.publicKey
      show(!!sub && settings.enabled)
    })
    .catch((err) => {
      toggle.textContent = 'Notifications unavailable'
      toast(err)
    })
  return toggle
}
