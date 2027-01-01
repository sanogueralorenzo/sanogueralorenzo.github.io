import { api } from '../connection'
import { toast } from '../ui'

export function notifications() {
  if (!('Notification' in window && 'PushManager' in window && 'serviceWorker' in navigator)) return
  let updating = false

  async function sync() {
    if (updating || !localStorage.device || Notification.permission !== 'granted') return
    updating = true
    try {
      const { publicKey } = await api('notifications')
      const { pushManager } = await navigator.serviceWorker.ready
      const key = Uint8Array.from(atob(publicKey.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0))
      let subscription = await pushManager.getSubscription()
      const current = subscription?.options.applicationServerKey
      if (subscription && current && new Uint8Array(current).toString() !== key.toString()) {
        await subscription.unsubscribe()
        subscription = null
      }
      subscription ??= await pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key })
      await api('subscribe', { subscription })
    } catch (error) {
      if (navigator.onLine) toast(error)
    } finally {
      updating = false
    }
  }

  if (Notification.permission === 'default') {
    const ask = async (event: Event) => {
      if (!event.isTrusted || event.target instanceof Element && event.target.closest('#mic, input[type=file]')) return
      document.removeEventListener('click', ask)
      document.removeEventListener('keydown', ask)
      if (Notification.permission === 'default') await Notification.requestPermission().catch(() => {})
      void sync()
    }
    document.addEventListener('click', ask)
    document.addEventListener('keydown', ask)
  }
  window.addEventListener('online', sync)
  document.addEventListener('visibilitychange', () => { if (!document.hidden) void sync() })
  void sync()
}
