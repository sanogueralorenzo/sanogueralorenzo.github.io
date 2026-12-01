package com.sanogueralorenzo.air.settings

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow

internal const val GOOGLE_CALENDAR = "com.google.android.calendar"
internal val DEFAULT_CALL_APPS = setOf("com.whatsapp", "com.whatsapp.w4b")

internal data class AlertPreferences(
    val enabled: Boolean,
    val phoneCalls: Boolean,
    val callApps: Set<String>,
    val calendarApp: String?,
    val apps: Set<String>,
) {
    fun allowsCallFrom(packageName: String, dialer: String?): Boolean =
        if (packageName == dialer) phoneCalls else packageName in callApps
}

internal class AlertSettings(context: Context) {
    private val preferences = context.getSharedPreferences("alerts", Context.MODE_PRIVATE)
    private val mutableState = MutableStateFlow(
        AlertPreferences(
            enabled = preferences.getBoolean("enabled", false),
            phoneCalls = preferences.getBoolean("calls", true),
            callApps = preferences.getStringSet("call_apps", DEFAULT_CALL_APPS).orEmpty().toSet(),
            calendarApp = preferences.getString("calendar", GOOGLE_CALENDAR)?.ifEmpty { null },
            apps = preferences.getStringSet("apps", emptySet()).orEmpty().toSet(),
        )
    )
    val state = mutableState.asStateFlow()

    fun setEnabled(enabled: Boolean) = update { copy(enabled = enabled) }
    fun setPhoneCalls(enabled: Boolean) = update { copy(phoneCalls = enabled) }
    fun setCalendar(packageName: String?) = update { copy(calendarApp = packageName) }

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
            putStringSet("apps", next.apps)
        }
        mutableState.value = next
    }
}
