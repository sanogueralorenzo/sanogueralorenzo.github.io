package com.sanogueralorenzo.air.settings

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.telecom.ConnectionService
import android.telecom.TelecomManager
import java.text.Collator

internal const val GOOGLE_CALENDAR = "com.google.android.calendar"
internal const val GMAIL = "com.google.android.gm"
internal const val OUTLOOK = "com.microsoft.office.outlook"
internal val DEFAULT_CALL_APPS = setOf("com.whatsapp", "com.whatsapp.w4b")

private val CALENDAR_PACKAGES = setOf(
    GOOGLE_CALENDAR, OUTLOOK, "com.android.calendar", "com.samsung.android.calendar",
    "com.appgenix.bizcal", "com.digibites.calendar", "org.fossify.calendar", "org.withouthat.acalendar",
)
private val EMAIL_PACKAGES = setOf(
    GMAIL, OUTLOOK, "com.android.email", "com.samsung.android.email.provider",
    "ch.protonmail.android", "com.fsck.k9", "com.readdle.spark", "com.yahoo.mobile.client.android.mail",
    "eu.faircode.email", "net.thunderbird.android",
)

internal data class AlertApp(
    val packageName: String,
    val label: String,
    val likelySupportsCalls: Boolean = false,
    val likelyCalendarApp: Boolean = false,
    val likelyEmailApp: Boolean = false,
)

internal fun missingAppLabel(packageName: String): String {
    val label = when (packageName) {
        GOOGLE_CALENDAR -> "Google Calendar"
        GMAIL -> "Gmail"
        OUTLOOK -> "Outlook"
        else -> packageName
    }
    return "$label · not installed"
}

internal fun defaultDialer(context: Context): String? = runCatching {
    context.getSystemService(TelecomManager::class.java)?.defaultDialerPackage
}.getOrNull()

internal fun alertApps(context: Context): List<AlertApp> {
    val packages = context.packageManager
    val collator = Collator.getInstance()
    val launcher = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER)
    val dialer = defaultDialer(context)
    val callingApps = DEFAULT_CALL_APPS.toMutableSet()
    packages.getInstalledPackages(PackageManager.PackageInfoFlags.of(PackageManager.GET_PERMISSIONS.toLong()))
        .filter { it.requestedPermissions?.contains(Manifest.permission.MANAGE_OWN_CALLS) == true }
        .mapTo(callingApps) { it.packageName }
    packages.queryIntentServices(Intent(ConnectionService.SERVICE_INTERFACE), PackageManager.ResolveInfoFlags.of(0))
        .filter { it.serviceInfo.permission == Manifest.permission.BIND_TELECOM_CONNECTION_SERVICE }
        .mapTo(callingApps) { it.serviceInfo.packageName }

    fun handlers(intent: Intent): Set<String> =
        packages.queryIntentActivities(intent, PackageManager.ResolveInfoFlags.of(0))
            .mapTo(mutableSetOf()) { it.activityInfo.packageName }

    val calendarApps = CALENDAR_PACKAGES +
        handlers(Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, Intent.CATEGORY_APP_CALENDAR)) +
        handlers(Intent(Intent.ACTION_INSERT).setType("vnd.android.cursor.dir/event"))
    val emailApps = EMAIL_PACKAGES +
        handlers(Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, Intent.CATEGORY_APP_EMAIL)) +
        handlers(Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:")))

    return packages.queryIntentActivities(launcher, PackageManager.ResolveInfoFlags.of(0))
        .distinctBy { it.activityInfo.packageName }
        .filter { it.activityInfo.packageName != context.packageName && it.activityInfo.packageName != dialer }
        .map {
            AlertApp(
                it.activityInfo.packageName,
                it.activityInfo.applicationInfo.loadLabel(packages).toString(),
                likelySupportsCalls = it.activityInfo.packageName in callingApps,
                likelyCalendarApp = it.activityInfo.packageName in calendarApps,
                likelyEmailApp = it.activityInfo.packageName in emailApps,
            )
        }
        .sortedWith { first, second -> collator.compare(first.label, second.label) }
}
