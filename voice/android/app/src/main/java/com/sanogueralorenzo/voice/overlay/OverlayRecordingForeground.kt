package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.pm.ServiceInfo
import com.sanogueralorenzo.voice.R
import com.sanogueralorenzo.voice.dictation.DictationError
import com.sanogueralorenzo.voice.dictation.record
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

internal class OverlayRecordingForeground(
    private val service: AccessibilityService
) {
    private val notification: Notification by lazy {
        val manager = service.getSystemService(NotificationManager::class.java)
        manager?.createNotificationChannel(
            NotificationChannel(
                NOTIFICATION_CHANNEL_ID,
                service.getString(R.string.overlay_notification_channel),
                NotificationManager.IMPORTANCE_LOW
            )
        )

        Notification.Builder(service, NOTIFICATION_CHANNEL_ID)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle(service.getString(R.string.overlay_notification_title))
            .setContentText(service.getString(R.string.overlay_notification_text))
            .setOngoing(true)
            .build()
    }

    suspend fun record(
        finish: CompletableDeferred<Unit>,
        onReady: () -> Unit,
        onLevel: (Float) -> Unit
    ): ByteArray = try {
        val ready = withContext(Dispatchers.IO) { notification }
        service.startForeground(NOTIFICATION_ID, ready, ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE)
        record(service, finish, onReady, onLevel)
    } catch (error: CancellationException) {
        throw error
    } catch (error: DictationError) {
        throw error
    } catch (_: Exception) {
        throw DictationError("Couldn’t record audio. Check microphone access and try again.")
    } finally {
        service.stopForeground(AccessibilityService.STOP_FOREGROUND_REMOVE)
    }

    private companion object {
        const val NOTIFICATION_CHANNEL_ID = "overlay_recording"
        const val NOTIFICATION_ID = 12057
    }
}
