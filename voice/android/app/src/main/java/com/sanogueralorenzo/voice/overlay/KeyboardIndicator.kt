package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.graphics.Color
import android.graphics.PixelFormat
import android.graphics.PorterDuff
import android.graphics.Rect
import android.view.Surface
import android.view.SurfaceControl
import com.sanogueralorenzo.voice.dictation.VoiceIcon
import com.sanogueralorenzo.voice.dictation.VoiceIndicator

private const val SIZE = 144

internal class KeyboardIndicator(
    private val service: AccessibilityService,
    dictation: OverlayDictation
) {
    private val control = SurfaceControl.Builder().setName("Voice")
        .setBufferSize(SIZE, SIZE).setFormat(PixelFormat.RGBA_8888).build()
    private val surface = Surface(control)
    private val indicator = VoiceIndicator({ dictation.level }, ::draw)
    private var windowId: Int? = null

    fun show(id: Int, frame: Rect, origin: Rect, state: DictationState) {
        if (windowId != id) {
            service.attachAccessibilityOverlayToWindow(id, control)
            windowId = id
        }
        val icon = when (state) {
            DictationState.Idle -> return hide()
            DictationState.Starting -> VoiceIcon.Preparing
            DictationState.Recording -> VoiceIcon.Listening
            DictationState.Transcribing -> VoiceIcon.Dictate
            DictationState.Shortening -> VoiceIcon.Shorten
        }
        indicator.show(icon, service.resources.configuration.isNightModeActive)
        val scale = frame.width().toFloat() / SIZE
        SurfaceControl.Transaction().use {
            it.setPosition(control, (frame.left - origin.left).toFloat(), (frame.top - origin.top).toFloat())
                .setScale(control, scale, scale).setLayer(control, 1).setVisibility(control, true).apply()
        }
    }

    fun hide() {
        indicator.stop()
        if (windowId == null) return
        SurfaceControl.Transaction().use { it.setVisibility(control, false).reparent(control, null).apply() }
        windowId = null
    }

    fun release() {
        hide()
        surface.release()
        control.release()
    }

    private fun draw() {
        val canvas = surface.lockCanvas(null)
        try {
            canvas.drawColor(Color.TRANSPARENT, PorterDuff.Mode.CLEAR)
            indicator.draw(canvas, canvas.width.toFloat())
        } finally {
            surface.unlockCanvasAndPost(canvas)
        }
    }
}
