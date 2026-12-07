package com.sanogueralorenzo.air.relay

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
import android.os.IBinder
import android.os.SystemClock
import android.service.notification.StatusBarNotification
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.sanogueralorenzo.air.MainActivity
import com.sanogueralorenzo.air.R
import com.sanogueralorenzo.air.air
import com.sanogueralorenzo.air.settings.AlertPermissions
import com.sanogueralorenzo.air.settings.defaultDialer
import dev.airpulse.fitbit_air.AirLink
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

internal class RelayService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val queue = AlertQueue()
    private val policy by lazy { InterruptionPolicy(this) }
    private val preferences get() = air.settings.state.value
    private var current: WristAlert? = null
    private var currentCallEnded: CompletableDeferred<Unit>? = null
    @Volatile private var invalidated = false
    private val unlockReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            policy.onUnlock()
        }
    }

    override fun onCreate() {
        super.onCreate()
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
            mutableRunning.value = true
            scope.launch {
                AirNotificationListener.connected.collect { manager.notify(NOTIFICATION_ID, notification()) }
            }
            scope.launch {
                while (true) deliver(queue.next())
            }
        }.isSuccess
    }

    fun post(notification: StatusBarNotification) {
        val settings = preferences
        if (!settings.enabled || notification.packageName == packageName) return
        val dialer = defaultDialer(this)
        val source = notification.packageName
        if (source != dialer && source !in settings.calendarApps && source !in settings.emailApps &&
            source !in settings.apps && source !in settings.callApps
        ) return
        val incoming = notification.isIncomingCall()
        if (!incoming) {
            queue.stopCall(notification.key)
            if (current?.kind == AlertKind.Call && current?.key == notification.key) invalidateCurrent()
        }

        val email = notification.isEmailAlert()
        val kind = when {
            incoming && settings.allowsCallFrom(source, dialer) -> AlertKind.Call
            incoming || source == dialer -> return
            !notification.isOrdinaryAlert() -> return
            source in settings.emailApps && email -> AlertKind.Email
            source in settings.calendarApps && !email && notification.isCalendarReminder() -> AlertKind.Calendar
            source in settings.emailApps && notification.isUncategorizedEmail() -> AlertKind.Email
            source in settings.apps -> AlertKind.App
            else -> return
        }
        val alert = notification.toAlert(kind) ?: return
        val eligible = policy.allowsWristAlert(kind)
        if (eligible && kind != AlertKind.Call && !policy.allows(alert, favorite = false)) return
        queue.post(alert, eligible)
    }

    fun remove(key: String) {
        queue.remove(key)
        if (current?.key == key) invalidateCurrent()
    }

    fun discardPending() {
        queue.clear()
        invalidateCurrent()
    }

    private fun invalidateCurrent() {
        invalidated = true
        currentCallEnded?.complete(Unit)
    }

    private fun stopWhenIdle() {
        discardPending()
        if (current == null) stopSelf()
    }

    private suspend fun deliver(alert: WristAlert) {
        val callEnded = if (alert.kind == AlertKind.Call) CompletableDeferred<Unit>() else null
        current = alert
        currentCallEnded = callEnded
        invalidated = false
        try {
            val favorite = policy.favoriteWhenNeeded(alert)
            val dialer = if (alert.kind == AlertKind.Call) defaultDialer(this) else null
            val allowed = {
                val settings = preferences
                !invalidated && settings.enabled && SystemClock.elapsedRealtime() < alert.expiresAt &&
                    policy.allowsWristAlert(alert.kind) &&
                    when (alert.kind) {
                        AlertKind.Call -> settings.allowsCallFrom(alert.source, dialer)
                        AlertKind.Calendar -> alert.source in settings.calendarApps
                        AlertKind.Email -> alert.source in settings.emailApps
                        AlertKind.App -> alert.source in settings.apps
                    } && policy.allows(alert, favorite)
            }
            if (allowed()) {
                val pattern = when (alert.kind) {
                    AlertKind.Call -> AirLink.Pattern.Call
                    AlertKind.Calendar -> AirLink.Pattern.Calendar
                    AlertKind.Email, AlertKind.App -> AirLink.Pattern.Alert
                }
                air.band.buzz(pattern, alert.expiresAt, allowed, callEnded = callEnded) { acknowledgedAt ->
                    policy.recordDelivery(alert.kind, acknowledgedAt)
                }
            }
        } finally {
            current = null
            currentCallEnded = null
            if (!preferences.enabled) stopSelf()
        }
    }

    private fun notification(): Notification {
        val pendingFlags = PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), pendingFlags)
        val stop = PendingIntent.getService(
            this, 1, Intent(this, RelayService::class.java).setAction(ACTION_STOP), pendingFlags,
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
        unregisterReceiver(unlockReceiver)
        discardPending()
        scope.cancel()
        if (active === this) {
            active = null
            mutableRunning.value = false
        }
        stopForeground(STOP_FOREGROUND_REMOVE)
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    internal companion object {
        private const val CHANNEL = "relay"
        private const val NOTIFICATION_ID = 1
        private const val ACTION_STOP = "com.sanogueralorenzo.air.STOP"
        private val mutableRunning = MutableStateFlow(false)
        val running = mutableRunning.asStateFlow()
        var active: RelayService? = null
            private set

        fun recover(context: Context) {
            if (active != null || !context.air.settings.state.value.enabled || !AlertPermissions.read(context).ready) return
            runCatching { ContextCompat.startForegroundService(context, Intent(context, RelayService::class.java)) }
        }

        fun stop(context: Context) {
            active?.stopWhenIdle() ?: context.stopService(Intent(context, RelayService::class.java))
        }
    }
}
