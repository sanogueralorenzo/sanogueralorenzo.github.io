package com.sanogueralorenzo.voice.overlay

import android.Manifest
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.provider.Settings
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update

data class OverlayConfig(val sizeDp: Int, val position: Pair<Int, Int>? = null)

data class OverlayPositions(val portrait: OverlayConfig, val landscape: OverlayConfig)

@Inject
@SingleIn(AppScope::class)
class OverlayRepository(private val context: Context) {
    private val positioning = MutableStateFlow(false)
    private val configs = MutableStateFlow(OverlayPositions(OverlayConfig(36), OverlayConfig(36)))
    private val swipe = MutableStateFlow(false)
    val swipeToDelegate = swipe.asStateFlow()
    val positions = configs.asStateFlow()
    val livePositions = combine(positions, positioning) { value, preview -> value.takeUnless { preview } }

    fun setSwipeToDelegate(enabled: Boolean) {
        swipe.value = enabled
    }

    fun setPositioning(active: Boolean) {
        positioning.value = active
    }

    fun update(inLandscape: Boolean, change: (OverlayConfig) -> OverlayConfig) {
        configs.update {
            if (inLandscape) it.copy(landscape = change(it.landscape))
            else it.copy(portrait = change(it.portrait))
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
