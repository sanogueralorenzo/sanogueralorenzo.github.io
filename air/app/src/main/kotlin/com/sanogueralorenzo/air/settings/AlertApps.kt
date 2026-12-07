package com.sanogueralorenzo.air.settings

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.telecom.ConnectionService
import android.telecom.TelecomManager
import java.text.Collator

internal data class AlertApp(val packageName: String, val label: String, val likelySupportsCalls: Boolean)

internal fun missingCalendarLabel(packageName: String): String =
    if (packageName == GOOGLE_CALENDAR) "Google Calendar · not installed" else "$packageName · not installed"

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
    return packages.queryIntentActivities(launcher, PackageManager.ResolveInfoFlags.of(0))
        .distinctBy { it.activityInfo.packageName }
        .filter { it.activityInfo.packageName != context.packageName && it.activityInfo.packageName != dialer }
        .map {
            AlertApp(
                it.activityInfo.packageName,
                it.activityInfo.applicationInfo.loadLabel(packages).toString(),
                it.activityInfo.packageName in callingApps,
            )
        }
        .sortedWith { first, second -> collator.compare(first.label, second.label) }
}
