package com.sanogueralorenzo.agentremote

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.work.*
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.withTimeoutOrNull
import remote.AndroidDevice
import remote.Connection
import remote.Problem
import remote.Turn

private const val channel = "results"
private const val thread = "thread"

fun Context.watchResult(key: String) {
    if (!getSystemService(NotificationManager::class.java).areNotificationsEnabled()) return
    val work = OneTimeWorkRequestBuilder<Attention>()
        .setBackoffCriteria(BackoffPolicy.LINEAR, 10, TimeUnit.SECONDS)
        .setInputData(workDataOf(thread to key))
        .setConstraints(Constraints.Builder().setRequiredNetworkType(NetworkType.CONNECTED).build())
        .build()
    WorkManager.getInstance(this).enqueueUniqueWork(key, ExistingWorkPolicy.KEEP, work)
}

fun Context.viewResult(key: String) {
    WorkManager.getInstance(this).cancelUniqueWork(key)
    getSystemService(NotificationManager::class.java).cancel(key, 1)
}

class Attention(context: Context, params: WorkerParameters) : CoroutineWorker(context, params) {
    override suspend fun doWork(): Result {
        val key = inputData.getString(thread) ?: return Result.failure()
        val device = AndroidDevice(applicationContext) { false }
        val link = device.load().ifEmpty { return Result.success() }
        val client = Connection(device, link)
        try {
            return withTimeoutOrNull(480_000) {
                var backoff = 1000L
                while (true) {
                    val update = try {
                        client.call("attention", key)
                    } catch (e: CancellationException) {
                        throw e
                    } catch (e: Exception) {
                        if (e is Problem && (e.expired || e.message?.startsWith("Thread no longer") == true)) break
                        if (backoff > 8000) return@withTimeoutOrNull Result.retry()
                        delay(backoff)
                        backoff *= 2
                        continue
                    }
                    backoff = 1000L
                    if (!update.done) continue
                    val turn = update.turn
                    if (turn != null && !isStopped && device.load() == link) alert(key, turn)
                    break
                }
                Result.success()
            } ?: Result.retry()
        } finally {
            client.close()
        }
    }

    private fun alert(key: String, turn: Turn) = with(applicationContext) {
        val manager = getSystemService(NotificationManager::class.java)
        if (!manager.areNotificationsEnabled()) return@with
        val seen = getSharedPreferences(channel, Context.MODE_PRIVATE)
        val event = turn.approvalId ?: turn.id
        if (seen.getString(key, null) == event) return@with
        manager.createNotificationChannel(NotificationChannel(channel, "Codex results", NotificationManager.IMPORTANCE_DEFAULT))
        val open = Intent(this, MainActivity::class.java).apply {
            data = Uri.parse("agentremote://result/$key")
            flags = Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
        }
        val title = when {
            turn.approval != null -> "Codex needs approval"
            turn.error.isNotBlank() -> "Codex couldn’t finish"
            else -> "Codex finished"
        }
        val preview = (turn.approval ?: turn.error.ifBlank { turn.answer.ifBlank { turn.question } }).take(420)
        val note = Notification.Builder(this, channel)
            .setSmallIcon(R.drawable.notification)
            .setContentTitle(title)
            .setContentText(preview)
            .setStyle(Notification.BigTextStyle().bigText(preview))
            .setVisibility(Notification.VISIBILITY_PRIVATE)
            .setContentIntent(PendingIntent.getActivity(this, 0, open, PendingIntent.FLAG_IMMUTABLE))
            .setAutoCancel(true)
            .build()
        manager.notify(key, 1, note)
        seen.edit().putString(key, event).apply()
    }
}
