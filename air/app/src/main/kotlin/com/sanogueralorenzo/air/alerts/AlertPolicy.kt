package com.sanogueralorenzo.air.alerts

import android.Manifest
import android.app.KeyguardManager
import android.app.NotificationManager
import android.content.Context
import android.media.AudioManager
import android.net.Uri
import android.os.PowerManager
import android.os.SystemClock
import android.provider.ContactsContract
import com.sanogueralorenzo.air.settings.AlertPermissions
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

internal class AlertPolicy(private val context: Context) {
    private val notifications = context.getSystemService(NotificationManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    private val keyguard = context.getSystemService(KeyguardManager::class.java)
    private val audio = context.getSystemService(AudioManager::class.java)
    @Volatile private var appCooldownUntil = 0L
    @Volatile private var calendarCooldownUntil = 0L
    private var lastUnlockAt = -1L

    fun allowsWristAlert(kind: AlertKind): Boolean {
        if (power.isInteractive && !keyguard.isKeyguardLocked) return false
        val cooldownUntil = when (kind) {
            AlertKind.Call -> 0L
            AlertKind.Calendar -> calendarCooldownUntil
            AlertKind.Email, AlertKind.App -> appCooldownUntil
        }
        if (SystemClock.elapsedRealtime() < cooldownUntil) return false
        return when (audio.mode) {
            AudioManager.MODE_RINGTONE -> kind == AlertKind.Call
            AudioManager.MODE_IN_CALL, AudioManager.MODE_IN_COMMUNICATION,
            AudioManager.MODE_CALL_REDIRECT, AudioManager.MODE_COMMUNICATION_REDIRECT -> false
            else -> true
        }
    }

    fun onUnlock() {
        lastUnlockAt = SystemClock.elapsedRealtime()
        appCooldownUntil = 0L
    }

    fun recordDelivery(kind: AlertKind, acknowledgedAt: Long) {
        val cooldownUntil = acknowledgedAt + COOLDOWN_MILLIS
        when (kind) {
            AlertKind.Call -> Unit
            AlertKind.Calendar -> calendarCooldownUntil = cooldownUntil
            AlertKind.Email, AlertKind.App -> if (acknowledgedAt > lastUnlockAt) appCooldownUntil = cooldownUntil
        }
    }

    suspend fun favoriteWhenNeeded(alert: WristAlert): Boolean =
        alert.kind == AlertKind.Call &&
            notifications.currentInterruptionFilter == NotificationManager.INTERRUPTION_FILTER_PRIORITY &&
            alert.caller?.let { uri -> withContext(Dispatchers.IO) { isFavorite(uri) } } == true

    fun allows(alert: WristAlert, favorite: Boolean): Boolean {
        val rank = AirNotificationListener.rank(alert.key) ?: return false
        if (rank.importance < NotificationManager.IMPORTANCE_DEFAULT) return false
        return when (notifications.currentInterruptionFilter) {
            NotificationManager.INTERRUPTION_FILTER_ALL -> true
            NotificationManager.INTERRUPTION_FILTER_PRIORITY ->
                rank.matchesInterruptionFilter() && (alert.kind != AlertKind.Call || favorite)
            NotificationManager.INTERRUPTION_FILTER_ALARMS ->
                alert.kind != AlertKind.Call && rank.matchesInterruptionFilter()
            else -> false
        }
    }

    private fun isFavorite(uri: Uri): Boolean {
        if (!AlertPermissions.granted(context, Manifest.permission.READ_CONTACTS)) return false
        return runCatching {
            when (uri.scheme) {
                "tel" -> queryFavorite(
                    Uri.withAppendedPath(ContactsContract.PhoneLookup.CONTENT_FILTER_URI, Uri.encode(uri.schemeSpecificPart)),
                    ContactsContract.PhoneLookup.CONTACT_ID,
                )
                "mailto" -> queryFavorite(
                    Uri.withAppendedPath(
                        ContactsContract.CommonDataKinds.Email.CONTENT_LOOKUP_URI,
                        Uri.encode(uri.schemeSpecificPart),
                    ),
                    ContactsContract.CommonDataKinds.Email.CONTACT_ID,
                )
                "content" -> isContactItem(uri) &&
                    queryFavorite(uri, ContactsContract.Contacts._ID)
                else -> false
            }
        }.getOrDefault(false)
    }

    private fun isContactItem(uri: Uri): Boolean {
        val path = uri.pathSegments
        if (uri.authority != ContactsContract.AUTHORITY || path.firstOrNull() != "contacts") return false
        return when (path.size) {
            2 -> path[1].toLongOrNull() != null
            3 -> path[1] == "lookup"
            4 -> path[1] == "lookup" && path[3].toLongOrNull() != null
            else -> false
        }
    }

    private fun queryFavorite(uri: Uri, idColumn: String): Boolean {
        val contacts = mutableMapOf<Long, Boolean>()
        val columns = arrayOf(idColumn, ContactsContract.Contacts.STARRED)
        context.contentResolver.query(uri, columns, null, null, null)?.use { cursor ->
            while (cursor.moveToNext()) {
                contacts[cursor.getLong(0)] = cursor.getInt(1) == 1
            }
        }
        return contacts.values.singleOrNull() == true
    }

    private companion object {
        const val COOLDOWN_MILLIS = 60_000L
    }
}
