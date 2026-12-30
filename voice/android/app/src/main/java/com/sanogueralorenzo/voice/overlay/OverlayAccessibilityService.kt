package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.AccessibilityServiceInfo
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Point
import android.graphics.Rect
import android.os.Build
import android.view.View
import android.view.WindowManager
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityWindowInfo
import android.widget.Toast
import androidx.core.content.ContextCompat
import com.sanogueralorenzo.voice.VoiceApp
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

class OverlayAccessibilityService : AccessibilityService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val graph by lazy { (application as VoiceApp).appGraph }
    private val repository by lazy { graph.overlayRepository }
    private var positions: OverlayPositions? = null
    private var hideJob: Job? = null
    private val dictation by lazy { OverlayDictation(this, graph.voiceApi, scope, ::update) }
    private val window by lazy {
        val mic = View(this).apply {
            isHapticFeedbackEnabled = false
            setOnClickListener { dictation.tap() }
            setOnLongClickListener {
                dictation.shorten()
                true
            }
        }
        OverlayWindow(mic, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY)
    }
    private val screenOff = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = dictation.cancel()
    }

    override fun onServiceConnected() {
        if (Build.VERSION.SDK_INT >= 33) {
            serviceInfo = serviceInfo.apply {
                flags = flags or AccessibilityServiceInfo.FLAG_INPUT_METHOD_EDITOR
            }
        }
        ContextCompat.registerReceiver(this, screenOff, IntentFilter(Intent.ACTION_SCREEN_OFF), ContextCompat.RECEIVER_NOT_EXPORTED)
        scope.launch {
            try {
                graph.account.restore()
            } catch (_: Exception) {
                Toast.makeText(this@OverlayAccessibilityService, "Open Voice to check your saved account.", Toast.LENGTH_SHORT).show()
            }
            combine(repository.livePositions, graph.account.state) { value, account ->
                value.takeIf { account.active != null }
            }.collect {
                positions = it
                update()
            }
        }
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) = update()
    override fun onInterrupt() = dictation.cancel()

    override fun onDestroy() {
        runCatching { unregisterReceiver(screenOff) }
        scope.cancel()
        dictation.cancel()
        window.hide()
        super.onDestroy()
    }

    private fun keyboard() = windows.firstOrNull { it.type == AccessibilityWindowInfo.TYPE_INPUT_METHOD }

    private fun update() {
        if (!scope.isActive) return
        val current = positions
        if (current == null || !repository.hasRecordAudioPermission()) {
            window.hide()
            dictation.cancel()
            return
        }
        val keyboard = keyboard()
        if (keyboard == null) {
            window.hide()
            if (dictation.recording && hideJob == null) {
                hideJob = scope.launch {
                    delay(200)
                    hideJob = null
                    if (keyboard() == null) dictation.cancel()
                }
            }
            return
        }
        hideJob?.cancel()
        hideJob = null
        val bounds = Rect().also(keyboard::getBoundsInScreen)
        val display = displaySize()
        val top = bounds.top.takeIf { bounds.height() > 0 }
        val layout = OverlayLayout(display.x, display.y, top, resources.displayMetrics.density)
        window.view.contentDescription = dictation.description
        window.show(layout.frame(layout.config(current)))
    }

    @Suppress("DEPRECATION")
    private fun displaySize(): Point {
        val manager = requireNotNull(getSystemService(WindowManager::class.java))
        if (Build.VERSION.SDK_INT < 30) return Point().also(manager.defaultDisplay::getRealSize)
        val bounds = manager.currentWindowMetrics.bounds
        return Point(bounds.width(), bounds.height())
    }
}
