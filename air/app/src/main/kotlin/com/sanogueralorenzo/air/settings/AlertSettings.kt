package com.sanogueralorenzo.air.settings

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow

internal const val GOOGLE_CALENDAR = "com.google.android.calendar"
internal val DEFAULT_CALL_APPS = setOf("com.whatsapp", "com.whatsapp.w4b")

internal enum class EmailApp(val label: String, val packageName: String) {
    Gmail("Gmail", "com.google.android.gm"),
    Outlook("Outlook", "com.microsoft.office.outlook"),
}

internal fun isEmailApp(packageName: String): Boolean = EmailApp.entries.any { it.packageName == packageName }

internal data class AlertPreferences(
    val enabled: Boolean,
    val phoneCalls: Boolean,
    val callApps: Set<String>,
    val calendarApp: String?,
    val emailEnabled: Boolean,
    val emailApp: EmailApp,
    val apps: Set<String>,
) {
    fun allowsCallFrom(packageName: String, dialer: String?): Boolean =
        if (packageName == dialer) phoneCalls else packageName in callApps

    fun allowsEmailFrom(packageName: String): Boolean =
        emailEnabled && packageName == emailApp.packageName
}

internal class AlertSettings(context: Context) {
    private val preferences = context.getSharedPreferences("alerts", Context.MODE_PRIVATE)
    private val mutableState = MutableStateFlow(
        AlertPreferences(
            enabled = preferences.getBoolean("enabled", false),
            phoneCalls = preferences.getBoolean("calls", true),
            callApps = preferences.getStringSet("call_apps", DEFAULT_CALL_APPS).orEmpty().toSet(),
            calendarApp = preferences.getString("calendar", GOOGLE_CALENDAR)?.ifEmpty { null },
            emailEnabled = preferences.getBoolean("email_enabled", false),
            emailApp = EmailApp.entries.firstOrNull { it.packageName == preferences.getString("email_app", null) }
                ?: EmailApp.Gmail,
            apps = preferences.getStringSet("apps", emptySet()).orEmpty().filterNot(::isEmailApp).toSet(),
        )
    )
    val state = mutableState.asStateFlow()

    fun setEnabled(enabled: Boolean) = update { copy(enabled = enabled) }
    fun setPhoneCalls(enabled: Boolean) = update { copy(phoneCalls = enabled) }
    fun setCalendar(packageName: String?) = update { copy(calendarApp = packageName) }
    fun setEmailEnabled(enabled: Boolean) = update { copy(emailEnabled = enabled) }
    fun setEmailApp(app: EmailApp) = update { copy(emailApp = app) }

    fun setCallApp(packageName: String, enabled: Boolean) = update {
        copy(callApps = if (enabled) callApps + packageName else callApps - packageName)
    }

    fun setApp(packageName: String, enabled: Boolean) = update {
        copy(apps = if (enabled) apps + packageName else apps - packageName)
    }

    private fun update(transform: AlertPreferences.() -> AlertPreferences) {
        val next = mutableState.value.transform()
        preferences.edit {
            putBoolean("enabled", next.enabled)
            putBoolean("calls", next.phoneCalls)
            putStringSet("call_apps", next.callApps)
            putString("calendar", next.calendarApp.orEmpty())
            putBoolean("email_enabled", next.emailEnabled)
            putString("email_app", next.emailApp.packageName)
            putStringSet("apps", next.apps)
        }
        mutableState.value = next
    }
}
