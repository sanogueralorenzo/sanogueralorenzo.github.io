package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.animation.ValueAnimator
import android.graphics.Color
import android.graphics.PixelFormat
import android.graphics.PorterDuff
import android.graphics.Rect
import android.view.Surface
import android.view.SurfaceControl
import android.view.animation.LinearInterpolator

private const val SIZE = 144

internal class KeyboardIndicator(private val service: AccessibilityService) {
    private val control = SurfaceControl.Builder().setName("Voice")
        .setBufferSize(SIZE, SIZE).setFormat(PixelFormat.RGBA_8888).build()
    private val surface = Surface(control)
    private val badge = DictationBadge()
    private val spinner = ValueAnimator.ofFloat(0f, 1f).apply {
        duration = 1100
        repeatCount = ValueAnimator.INFINITE
        interpolator = LinearInterpolator()
        addUpdateListener {
            try {
                draw(it.animatedFraction * 360f)
            } catch (_: RuntimeException) {
                cancel()
            }
        }
    }
    private var windowId: Int? = null
    private var drawn = DictationState.Idle

    fun show(id: Int, frame: Rect, origin: Rect, state: DictationState) {
        if (windowId != id) {
            service.attachAccessibilityOverlayToWindow(id, control)
            windowId = id
        }
        if (drawn != state) {
            spinner.cancel()
            drawn = state
            draw(0f)
            if (state != DictationState.Recording && ValueAnimator.areAnimatorsEnabled()) spinner.start()
        }
        val scale = frame.width().toFloat() / SIZE
        SurfaceControl.Transaction().use {
            it.setPosition(control, (frame.left - origin.left).toFloat(), (frame.top - origin.top).toFloat())
                .setScale(control, scale, scale).setLayer(control, 1).setVisibility(control, true).apply()
        }
    }

    fun hide() {
        spinner.cancel()
        if (windowId == null) return
        SurfaceControl.Transaction().use { it.setVisibility(control, false).reparent(control, null).apply() }
        windowId = null
        drawn = DictationState.Idle
    }

    fun release() {
        hide()
        surface.release()
        control.release()
    }

    private fun draw(angle: Float) {
        val canvas = surface.lockCanvas(null)
        try {
            canvas.drawColor(Color.TRANSPARENT, PorterDuff.Mode.CLEAR)
            badge.draw(canvas, drawn, canvas.width.toFloat(), angle)
        } finally {
            surface.unlockCanvasAndPost(canvas)
        }
    }
}
