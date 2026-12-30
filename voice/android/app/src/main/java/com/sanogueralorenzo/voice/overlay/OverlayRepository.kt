package com.sanogueralorenzo.voice.overlay

import android.Manifest
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.provider.Settings
import androidx.datastore.preferences.core.MutablePreferences
import androidx.datastore.preferences.core.Preferences
import androidx.datastore.preferences.core.booleanPreferencesKey
import androidx.datastore.preferences.core.edit
import androidx.datastore.preferences.core.intPreferencesKey
import androidx.datastore.preferences.preferencesDataStore
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

private val Context.overlayDataStore by preferencesDataStore(name = "overlay_store")

data class OverlayConfig(val sizeDp: Int, val position: Pair<Int, Int>? = null)

data class OverlayPositions(val portrait: OverlayConfig, val landscape: OverlayConfig)

private class PositionKeys(prefix: String) {
    private val x = intPreferencesKey("${prefix}_x")
    private val y = intPreferencesKey("${prefix}_y")
    private val size = intPreferencesKey("${prefix}_size_dp")

    fun read(prefs: Preferences): OverlayConfig {
        val left = prefs[x]
        val top = prefs[y]
        val position = if (left != null && top != null) left to top else null
        return OverlayConfig(prefs[size] ?: 36, position)
    }

    fun write(prefs: MutablePreferences, config: OverlayConfig) {
        prefs[size] = config.sizeDp
        if (config.position == null) {
            prefs.remove(x)
            prefs.remove(y)
        } else {
            prefs[x] = config.position.first
            prefs[y] = config.position.second
        }
    }
}

@Inject
@SingleIn(AppScope::class)
class OverlayRepository(private val context: Context) {
    private val store = context.overlayDataStore
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO.limitedParallelism(1))
    private val positioning = MutableStateFlow(false)

    private val swipeKey = booleanPreferencesKey("swipe_to_delegate")
    val swipeToDelegate = store.data.map { it[swipeKey] == true }.stateIn(scope, SharingStarted.Eagerly, false)

    fun setSwipeToDelegate(enabled: Boolean) {
        scope.launch { store.edit { it[swipeKey] = enabled } }
    }

    private val portrait = PositionKeys("overlay_bubble")
    private val landscape = PositionKeys("overlay_landscape_bubble")
    val positions = store.data.map { OverlayPositions(portrait.read(it), landscape.read(it)) }
    val livePositions = combine(positions, positioning) { value, preview -> value.takeUnless { preview } }

    fun setPositioning(active: Boolean) {
        positioning.value = active
    }

    fun update(inLandscape: Boolean, change: (OverlayConfig) -> OverlayConfig) {
        val keys = if (inLandscape) landscape else portrait
        scope.launch {
            store.edit { prefs -> keys.write(prefs, change(keys.read(prefs))) }
        }
    }

    fun hasRecordAudioPermission() =
        context.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED

    fun isAccessibilityServiceEnabled(): Boolean {
        val resolver = context.contentResolver
        if (Settings.Secure.getInt(resolver, Settings.Secure.ACCESSIBILITY_ENABLED, 0) != 1) return false
        val service = ComponentName(context, OverlayAccessibilityService::class.java)
        return Settings.Secure.getString(resolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES)
            .orEmpty().split(':').any { ComponentName.unflattenFromString(it) == service }
    }
}
