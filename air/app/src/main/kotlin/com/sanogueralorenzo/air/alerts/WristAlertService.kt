package com.sanogueralorenzo.air.alerts

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.media.AudioManager
import android.os.IBinder
import android.os.SystemClock
import android.service.notification.StatusBarNotification
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.sanogueralorenzo.air.MainActivity
import com.sanogueralorenzo.air.R
import com.sanogueralorenzo.air.air
import com.sanogueralorenzo.air.band.BuzzPattern
import com.sanogueralorenzo.air.settings.AlertPermissions
import com.sanogueralorenzo.air.settings.defaultDialer
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.job
import kotlinx.coroutines.launch

internal class WristAlertService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val queue = AlertQueue()
    private val policy by lazy { AlertPolicy(this) }
    private val preferences get() = air.settings.state.value
    private var current: Delivery? = null

    private class Delivery(val alert: WristAlert, val job: Job) {
        var allowed: (() -> Boolean)? = null
    }

    private val modeListener = AudioManager.OnModeChangedListener { recheckCurrent() }

    private val unlockReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            policy.onUnlock()
            current?.job?.cancel()
        }
    }

    override fun onCreate() {
        super.onCreate()
        getSystemService(AudioManager::class.java).addOnModeChangedListener(mainExecutor, modeListener)
        ContextCompat.registerReceiver(this, unlockReceiver, IntentFilter(Intent.ACTION_USER_PRESENT), ContextCompat.RECEIVER_EXPORTED)
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) air.settings.setEnabled(false)
        if (!preferences.enabled || !AlertPermissions.read(this).ready) {
            stopWhenIdle()
            return START_NOT_STICKY
        }
        if (active !== this && !enterForeground()) {
            stopSelf()
            return START_NOT_STICKY
        }
        return START_STICKY
    }

    private fun enterForeground(): Boolean {
        val manager = getSystemService(NotificationManager::class.java)
        manager.createNotificationChannel(
            NotificationChannel(CHANNEL, getString(R.string.relay_channel), NotificationManager.IMPORTANCE_LOW).apply {
                setShowBadge(false)
            },
        )
        return runCatching {
            ServiceCompat.startForeground(this, NOTIFICATION_ID, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
            active = this
            scope.launch {
                AirNotificationListener.connected.collect { manager.notify(NOTIFICATION_ID, notification()) }
            }
            scope.launch {
                while (true) {
                    val alert = queue.next()
                    launch(start = CoroutineStart.UNDISPATCHED) { deliver(alert) }.join()
                }
            }
        }.isSuccess
    }

    fun post(notification: StatusBarNotification) {
        val settings = preferences
        if (!settings.enabled || notification.packageName == packageName) return
        val dialer = defaultDialer(this)
        val kind = notification.alertKind(settings, dialer)
        if (kind != AlertKind.Call) {
            queue.stopCall(notification.key)
            cancelCurrentIf { it.kind == AlertKind.Call && it.key == notification.key }
        }
        if (kind == null) return
        val alert = notification.toAlert(kind) ?: return
        val eligible = policy.allowsWristAlert(kind) &&
            (kind != AlertKind.Call || settings.allowsCallFrom(alert.source, dialer))
        if (eligible && kind != AlertKind.Call && !policy.allows(alert, favorite = false)) return
        queue.post(alert, eligible)
        if (kind == AlertKind.Call) cancelCurrentIf { it.kind != AlertKind.Call }
    }

    fun remove(key: String) {
        queue.remove(key)
        cancelCurrentIf { it.key == key }
    }

    fun recheckCurrent() {
        val delivery = current ?: return
        if (delivery.allowed?.invoke() == false) delivery.job.cancel()
    }

    fun discardPending() {
        queue.clear()
        current?.job?.cancel()
    }

    private inline fun cancelCurrentIf(matches: (WristAlert) -> Boolean) {
        val delivery = current ?: return
        if (matches(delivery.alert)) delivery.job.cancel()
    }

    private fun stopWhenIdle() {
        discardPending()
        if (current == null) stopSelf()
    }

    private suspend fun deliver(alert: WristAlert) {
        val job = currentCoroutineContext().job
        val delivery = Delivery(alert, job)
        current = delivery
        try {
            val favorite = policy.favoriteWhenNeeded(alert)
            val dialer = if (alert.kind == AlertKind.Call) defaultDialer(this) else null
            val allowed = {
                val settings = preferences
                job.isActive && settings.enabled && SystemClock.elapsedRealtime() < alert.expiresAt &&
                    policy.allowsWristAlert(alert.kind) &&
                    when (alert.kind) {
                        AlertKind.Call -> settings.allowsCallFrom(alert.source, dialer)
                        AlertKind.Calendar -> alert.source in settings.calendarApps
                        AlertKind.Email -> alert.source in settings.emailApps
                        AlertKind.App -> alert.source in settings.apps
                    } && policy.allows(alert, favorite)
            }
            if (allowed()) {
                delivery.allowed = allowed
                val pattern = when (alert.kind) {
                    AlertKind.Call -> BuzzPattern.Call
                    AlertKind.Calendar -> BuzzPattern.Calendar
                    AlertKind.Email, AlertKind.App -> BuzzPattern.Alert
                }
                air.band.buzz(pattern, alert.expiresAt, allowed) { acknowledgedAt ->
                    policy.recordDelivery(alert.kind, acknowledgedAt)
                }
            }
        } finally {
            current = null
            if (!preferences.enabled) stopSelf()
        }
    }

    private fun notification(): Notification {
        val pendingFlags = PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), pendingFlags)
        val stop = PendingIntent.getService(
            this, 1, Intent(this, WristAlertService::class.java).setAction(ACTION_STOP), pendingFlags,
        )
        return Notification.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_air)
            .setContentTitle(getString(R.string.app_name))
            .setContentText(getString(if (AirNotificationListener.connected.value) R.string.relay_active else R.string.relay_waiting))
            .setContentIntent(open)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setVisibility(Notification.VISIBILITY_PRIVATE)
            .addAction(Notification.Action.Builder(null, getString(R.string.relay_stop), stop).build())
            .build()
    }

    override fun onDestroy() {
        getSystemService(AudioManager::class.java).removeOnModeChangedListener(modeListener)
        unregisterReceiver(unlockReceiver)
        discardPending()
        scope.cancel()
        if (active === this) active = null
        stopForeground(STOP_FOREGROUND_REMOVE)
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    internal companion object {
        private const val CHANNEL = "relay"
        private const val NOTIFICATION_ID = 1
        private const val ACTION_STOP = "com.sanogueralorenzo.air.STOP"
        var active: WristAlertService? = null
            private set

        fun recover(context: Context) {
            if (active != null || !context.air.settings.state.value.enabled || !AlertPermissions.read(context).ready) return
            runCatching { ContextCompat.startForegroundService(context, Intent(context, WristAlertService::class.java)) }
        }

        fun stop(context: Context) {
            active?.stopWhenIdle() ?: context.stopService(Intent(context, WristAlertService::class.java))
        }
    }
}
