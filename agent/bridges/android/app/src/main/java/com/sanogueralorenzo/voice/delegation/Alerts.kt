package com.sanogueralorenzo.voice.delegation

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import androidx.core.content.edit
import com.sanogueralorenzo.voice.MainActivity
import com.sanogueralorenzo.voice.R
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import okhttp3.Call
import org.json.JSONObject

internal class Alerts(private val context: Context) {
    private val settings = context.getSharedPreferences("sessions", Context.MODE_PRIVATE)
    private val active = MutableStateFlow(settings.getBoolean("alerts", false))
    val enabled = active.asStateFlow()
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val manager = context.getSystemService(NotificationManager::class.java)
    private var host: Host? = null
    private var job: Job? = null
    @Volatile private var call: Call? = null

    fun enable(value: Boolean) {
        settings.edit { putBoolean("alerts", value) }
        active.value = value
        attach(host)
    }

    fun attach(target: Host?) {
        host = target
        job?.cancel()
        call?.cancel()
        if (target == null || !active.value) return
        manager.createNotificationChannel(NotificationChannel("sessions", "Sessions", NotificationManager.IMPORTANCE_DEFAULT))
        job = scope.launch {
            var retry = 1000L
            while (isActive) {
                try {
                    val stream = target.post("events")
                    call = stream
                    if (!isActive) return@launch
                    stream.execute().use { response ->
                        if (response.code == 401) return@launch
                        check(response.isSuccessful)
                        val source = response.body.source()
                        while (isActive) {
                            val line = source.readUtf8Line() ?: break
                            retry = 1000
                            if (line.isNotEmpty() && isActive) notify(JSONObject(line))
                        }
                    }
                } catch (_: Exception) {
                    retry = (retry * 2).coerceAtMost(60_000)
                }
                delay(retry)
            }
        }
    }

    private fun notify(event: JSONObject) {
        if (!manager.areNotificationsEnabled()) return
        val id = event.getString("id").hashCode()
        val intent = Intent(context, MainActivity::class.java).setAction("agent.SESSION")
            .putExtra("session", event.getString("session")).addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP)
        val open = PendingIntent.getActivity(context, id, intent, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        manager.notify("agent", id, Notification.Builder(context, "sessions")
            .setSmallIcon(R.drawable.ic_logo)
            .setContentTitle(event.getString("status"))
            .setContentText(event.getString("title"))
            .setVisibility(Notification.VISIBILITY_PRIVATE)
            .setContentIntent(open).setAutoCancel(true).build())
    }
}
