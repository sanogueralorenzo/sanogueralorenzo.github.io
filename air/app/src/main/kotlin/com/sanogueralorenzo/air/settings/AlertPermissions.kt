package com.sanogueralorenzo.air.settings

import android.Manifest
import android.app.NotificationManager
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import com.sanogueralorenzo.air.alerts.AirNotificationListener

internal data class AlertPermissions(
    val nearby: Boolean,
    val listener: Boolean,
    val favorites: Boolean,
) {
    val ready: Boolean get() = nearby && listener

    companion object {
        fun read(context: Context) = AlertPermissions(
            nearby = granted(context, Manifest.permission.BLUETOOTH_CONNECT),
            listener = context.getSystemService(NotificationManager::class.java)
                .isNotificationListenerAccessGranted(ComponentName(context, AirNotificationListener::class.java)),
            favorites = granted(context, Manifest.permission.READ_CONTACTS),
        )

        fun granted(context: Context, permission: String): Boolean =
            context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED
    }
}
