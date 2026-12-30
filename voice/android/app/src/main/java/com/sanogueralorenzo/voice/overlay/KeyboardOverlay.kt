package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.graphics.Rect
import android.hardware.display.DisplayManager
import android.view.Display
import android.view.WindowManager
import android.view.accessibility.AccessibilityWindowInfo

internal data class Keyboard(val id: Int, val bounds: Rect, val origin: Rect?)

internal fun AccessibilityService.keyboardWindow() =
    windows.firstOrNull { it.type == AccessibilityWindowInfo.TYPE_INPUT_METHOD }

internal fun AccessibilityService.keyboard(active: Boolean): Keyboard? {
    val window = keyboardWindow() ?: return null
    val origin = if (active) {
        window.root?.let { Rect().also(it::getBoundsInScreen) }
    } else null
    return Keyboard(window.id, Rect().also(window::getBoundsInScreen), origin)
}

internal class KeyboardOverlay(
    private val service: AccessibilityService,
    private val dictation: OverlayDictation
) {
    private var window: OverlayWindow? = null
    private var indicator: KeyboardIndicator? = null

    fun show(keyboard: Keyboard, positions: OverlayPositions, state: DictationState) {
        val overlay = window ?: createWindow().also { window = it }
        val bounds = keyboard.bounds
        val layout = overlay.layout(bounds.top.takeIf { bounds.height() > 0 })
        val frame = layout.frame(layout.config(positions))
        overlay.view.contentDescription = state.description
        overlay.show(frame)
        if (keyboard.origin == null || !bounds.contains(frame.centerX(), frame.centerY())) {
            indicator?.hide()
            return
        }
        try {
            val badge = indicator ?: KeyboardIndicator(service, dictation).also { indicator = it }
            badge.show(keyboard.id, frame, keyboard.origin, state)
        } catch (_: RuntimeException) {
            indicator?.release()
            indicator = null
        }
    }

    fun hide() {
        window?.hide()
        indicator?.hide()
    }

    fun release() {
        window?.hide()
        indicator?.release()
    }

    private fun createWindow(): OverlayWindow {
        val type = WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY
        val display = requireNotNull(service.getSystemService(DisplayManager::class.java)).getDisplay(Display.DEFAULT_DISPLAY)
        val context = service.createWindowContext(display, type, null)
        return OverlayWindow(createOverlayMic(context, dictation), type)
    }

    private fun OverlayWindow.layout(keyboardTop: Int?): OverlayLayout {
        val density = view.resources.displayMetrics.density
        val metrics = currentWindowMetrics
        val bounds = metrics.bounds
        val right = metrics.windowInsets.displayCutout?.safeInsetRight ?: 0
        return OverlayLayout(bounds.width(), bounds.height(), keyboardTop, density, right)
    }
}
