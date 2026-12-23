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
import kotlinx.coroutines.withTimeoutOrNull
import remote.AndroidDevice
import remote.ResultAlert
import remote.awaitResult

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
        return try {
            withTimeoutOrNull(480_000) {
                val result = device.awaitResult(key)
                if (result != null && !isStopped) alert(key, result)
                Result.success()
            } ?: Result.retry()
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            Result.retry()
        }
    }

    private fun alert(key: String, result: ResultAlert) = with(applicationContext) {
        val manager = getSystemService(NotificationManager::class.java)
        if (!manager.areNotificationsEnabled()) return@with
        val seen = getSharedPreferences(channel, Context.MODE_PRIVATE)
        if (seen.getString(key, null) == result.event) return@with
        manager.createNotificationChannel(NotificationChannel(channel, "Codex results", NotificationManager.IMPORTANCE_DEFAULT))
        val open = Intent(this, MainActivity::class.java).apply {
            data = Uri.parse("agentremote://result/$key")
            flags = Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
        }
        val note = Notification.Builder(this, channel)
            .setSmallIcon(R.drawable.notification)
            .setContentTitle(result.title)
            .setContentText(result.preview)
            .setStyle(Notification.BigTextStyle().bigText(result.preview))
            .setVisibility(Notification.VISIBILITY_PRIVATE)
            .setContentIntent(PendingIntent.getActivity(this, 0, open, PendingIntent.FLAG_IMMUTABLE))
            .setAutoCancel(true)
            .build()
        manager.notify(key, 1, note)
        seen.edit().putString(key, result.event).apply()
    }
}
