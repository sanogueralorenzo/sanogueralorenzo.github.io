package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Point
import android.graphics.Rect
import android.hardware.display.DisplayManager
import android.os.Build
import android.view.Display
import android.view.View
import android.view.WindowManager
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityWindowInfo
import android.widget.Toast
import androidx.core.content.ContextCompat
import com.sanogueralorenzo.voice.VoiceApp
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class OverlayAccessibilityService : AccessibilityService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val graph by lazy { (application as VoiceApp).appGraph }
    private val repository by lazy { graph.overlayRepository }
    private val updates = Channel<Unit>(Channel.CONFLATED)
    private var positions: OverlayPositions? = null
    private var hideJob: Job? = null
    private val dictation by lazy { OverlayDictation(this, graph.voiceApi, scope, ::update) }
    private var window: OverlayWindow? = null

    private fun createWindow(): OverlayWindow {
        val type = WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY
        val context = if (Build.VERSION.SDK_INT >= 31) {
            val display = requireNotNull(getSystemService(DisplayManager::class.java)).getDisplay(Display.DEFAULT_DISPLAY)
            createWindowContext(display, type, null)
        } else this
        val mic = View(context).apply {
            isHapticFeedbackEnabled = false
            setOnClickListener { dictation.tap() }
            setOnLongClickListener {
                dictation.shorten()
                true
            }
        }
        return OverlayWindow(mic, type)
    }

    private val screenOff = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = dictation.cancel()
    }

    override fun onServiceConnected() {
        ContextCompat.registerReceiver(this, screenOff, IntentFilter(Intent.ACTION_SCREEN_OFF), ContextCompat.RECEIVER_NOT_EXPORTED)
        scope.launch {
            for (event in updates) render()
        }
        scope.launch {
            try {
                graph.account.restore()
            } catch (error: CancellationException) {
                throw error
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
        window?.hide()
        super.onDestroy()
    }

    private fun keyboardBounds(): Rect? {
        val keyboard = windows.firstOrNull { it.type == AccessibilityWindowInfo.TYPE_INPUT_METHOD } ?: return null
        return Rect().also(keyboard::getBoundsInScreen)
    }

    private fun update() {
        updates.trySend(Unit)
    }

    private suspend fun render() {
        val current = positions
        val permitted = current != null && withContext(Dispatchers.IO) { repository.hasRecordAudioPermission() }
        if (!permitted) {
            window?.hide()
            dictation.cancel()
            return
        }
        val bounds = withContext(Dispatchers.IO) { keyboardBounds() }
        if (positions != current) return
        if (bounds == null) {
            window?.hide()
            if (dictation.recording && hideJob == null) {
                hideJob = scope.launch {
                    delay(200)
                    val hidden = withContext(Dispatchers.IO) { keyboardBounds() == null }
                    hideJob = null
                    if (hidden) dictation.cancel()
                }
            }
            return
        }
        hideJob?.cancel()
        hideJob = null
        val overlay = window ?: createWindow().also { window = it }
        val layout = overlayLayout(overlay.view, bounds.top.takeIf { bounds.height() > 0 })
        overlay.view.contentDescription = dictation.description
        overlay.show(layout.frame(layout.config(current)))
    }

    @Suppress("DEPRECATION")
    private fun overlayLayout(view: View, keyboardTop: Int?): OverlayLayout {
        val manager = requireNotNull(view.context.getSystemService(WindowManager::class.java))
        val density = view.resources.displayMetrics.density
        if (Build.VERSION.SDK_INT >= 30) {
            val metrics = manager.currentWindowMetrics
            val bounds = metrics.bounds
            val right = metrics.windowInsets.displayCutout?.safeInsetRight ?: 0
            return OverlayLayout(bounds.width(), bounds.height(), keyboardTop, density, right)
        }
        val display = manager.defaultDisplay
        val size = Point().also(display::getRealSize)
        val right = if (Build.VERSION.SDK_INT >= 29) display.cutout?.safeInsetRight ?: 0 else 0
        return OverlayLayout(size.x, size.y, keyboardTop, density, right)
    }
}
