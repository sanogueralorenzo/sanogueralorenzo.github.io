package com.sanogueralorenzo.air.alerts

import android.app.Notification
import android.app.Person
import android.net.Uri
import android.os.SystemClock
import android.service.notification.StatusBarNotification
import androidx.core.app.NotificationCompat
import com.sanogueralorenzo.air.settings.AlertPreferences
import com.sanogueralorenzo.air.settings.GMAIL
import com.sanogueralorenzo.air.settings.OUTLOOK

internal enum class AlertKind { Call, Calendar, Email, App }

internal data class WristAlert(
    val key: String,
    val source: String,
    val kind: AlertKind,
    val postedAt: Long,
    val expiresAt: Long,
    val caller: Uri?,
)

internal fun StatusBarNotification.alertKind(settings: AlertPreferences, dialer: String?): AlertKind? {
    val source = packageName
    if (source != dialer && source !in settings.calendarApps && source !in settings.emailApps &&
        source !in settings.apps && source !in settings.callApps
    ) return null
    if (isIncomingCall()) {
        return if (source == dialer || source in settings.callApps) AlertKind.Call else null
    }
    if (source == dialer || !isOrdinaryAlert()) return null
    val email = isEmailAlert()
    return when {
        source in settings.emailApps && email -> AlertKind.Email
        source in settings.calendarApps && !email && isCalendarReminder() -> AlertKind.Calendar
        source in settings.emailApps && isUncategorizedEmail() -> AlertKind.Email
        source in settings.apps -> AlertKind.App
        else -> null
    }
}

private fun StatusBarNotification.isIncomingCall(): Boolean {
    val alert = notification
    when (alert.extras.getInt(NotificationCompat.EXTRA_CALL_TYPE, NotificationCompat.CallStyle.CALL_TYPE_UNKNOWN)) {
        NotificationCompat.CallStyle.CALL_TYPE_INCOMING -> return true
        NotificationCompat.CallStyle.CALL_TYPE_ONGOING, NotificationCompat.CallStyle.CALL_TYPE_SCREENING -> return false
    }
    val channelId = alert.channelId.orEmpty()
    return alert.category != Notification.CATEGORY_MISSED_CALL &&
        alert.category != NotificationCompat.CATEGORY_VOICEMAIL &&
        !SETTLED_CALL.containsMatchIn(channelId) &&
        (alert.category == Notification.CATEGORY_CALL && (isOngoing || alert.fullScreenIntent != null) ||
            isOngoing && RINGING_CALL.containsMatchIn(channelId))
}

private fun StatusBarNotification.isCalendarReminder(): Boolean = notification.category.let {
    it == null || it == Notification.CATEGORY_EVENT || it == Notification.CATEGORY_REMINDER
}

private fun StatusBarNotification.isEmailAlert(): Boolean =
    notification.category == Notification.CATEGORY_EMAIL ||
        (packageName == OUTLOOK && notification.channelId?.startsWith("v2.MAI") == true)

private fun StatusBarNotification.isUncategorizedEmail(): Boolean =
    notification.category == null && packageName != GMAIL && packageName != OUTLOOK

private fun StatusBarNotification.isOrdinaryAlert(): Boolean =
    !isOngoing && notification.flags and Notification.FLAG_GROUP_SUMMARY == 0

internal fun StatusBarNotification.toAlert(kind: AlertKind): WristAlert? {
    val age = (System.currentTimeMillis() - postTime).coerceAtLeast(0)
    if (age >= LIFETIME_MILLIS) return null
    return WristAlert(
        key = key,
        source = packageName,
        kind = kind,
        postedAt = notification.`when`.takeIf { it > 0 } ?: postTime,
        expiresAt = SystemClock.elapsedRealtime() + LIFETIME_MILLIS - age,
        caller = if (kind == AlertKind.Call) notification.callerUri() else null,
    )
}

@Suppress("DEPRECATION")
private fun Notification.callerUri(): Uri? = runCatching {
    val caller = extras.getParcelable(Notification.EXTRA_CALL_PERSON, Person::class.java)
    val people = extras.getParcelableArrayList(Notification.EXTRA_PEOPLE_LIST, Person::class.java).orEmpty()
    val legacy = extras.getStringArray(Notification.EXTRA_PEOPLE).orEmpty()
    (listOfNotNull(caller?.uri) + people.mapNotNull(Person::getUri) + legacy)
        .asSequence()
        .map(Uri::parse)
        .filter { it.scheme == "tel" || it.scheme == "mailto" || it.scheme == "content" }
        .firstOrNull()
}.getOrNull()

private val RINGING_CALL = Regex("incoming|voip|ring", RegexOption.IGNORE_CASE)
private val SETTLED_CALL = Regex("ongoing|active|missed|voicemail|history", RegexOption.IGNORE_CASE)
private const val LIFETIME_MILLIS = 30_000L
