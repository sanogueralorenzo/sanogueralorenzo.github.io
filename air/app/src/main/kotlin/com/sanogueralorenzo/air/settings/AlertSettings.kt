package com.sanogueralorenzo.air.settings

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow

internal data class AlertPreferences(
    val enabled: Boolean,
    val phoneCalls: Boolean,
    val callApps: Set<String>,
    val calendarApps: Set<String>,
    val emailApps: Set<String>,
    val apps: Set<String>,
) {
    fun allowsCallFrom(packageName: String, dialer: String?): Boolean =
        if (packageName == dialer) phoneCalls else packageName in callApps
}

internal class AlertSettings(context: Context) {
    private val preferences = context.getSharedPreferences("alerts", Context.MODE_PRIVATE).also { prefs ->
        val calendar = prefs.getString("calendar", null)
        val email = prefs.getString("email_app", null)
        val hadEmailSwitch = prefs.contains("email_enabled")
        if (calendar != null || email != null || hadEmailSwitch) {
            prefs.edit {
                if (calendar != null && !prefs.contains("calendar_apps")) {
                    putStringSet("calendar_apps", setOfNotNull(calendar.ifEmpty { null }))
                }
                if (hadEmailSwitch || email != null) {
                    val selected = if (prefs.getBoolean("email_enabled", false)) {
                        prefs.getStringSet("email_apps", null) ?: setOf(email ?: GMAIL)
                    } else {
                        emptySet()
                    }
                    putStringSet("email_apps", selected)
                }
                remove("calendar")
                remove("email_app")
                remove("email_enabled")
            }
        }
    }
    private val mutableState = MutableStateFlow(
        AlertPreferences(
            enabled = preferences.getBoolean("enabled", false),
            phoneCalls = preferences.getBoolean("calls", true),
            callApps = preferences.getStringSet("call_apps", DEFAULT_CALL_APPS).orEmpty().toSet(),
            calendarApps = preferences.getStringSet("calendar_apps", setOf(GOOGLE_CALENDAR)).orEmpty().toSet(),
            emailApps = preferences.getStringSet("email_apps", emptySet()).orEmpty().toSet(),
            apps = preferences.getStringSet("apps", emptySet()).orEmpty().toSet(),
        )
    )
    val state = mutableState.asStateFlow()

    fun setEnabled(enabled: Boolean) = update { copy(enabled = enabled) }
    fun setPhoneCalls(enabled: Boolean) = update { copy(phoneCalls = enabled) }

    fun setCalendarApp(packageName: String, enabled: Boolean) = update {
        copy(calendarApps = if (enabled) calendarApps + packageName else calendarApps - packageName)
    }

    fun setEmailApp(packageName: String, enabled: Boolean) = update {
        copy(emailApps = if (enabled) emailApps + packageName else emailApps - packageName)
    }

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
            putStringSet("calendar_apps", next.calendarApps)
            putStringSet("email_apps", next.emailApps)
            putStringSet("apps", next.apps)
        }
        mutableState.value = next
    }
}
