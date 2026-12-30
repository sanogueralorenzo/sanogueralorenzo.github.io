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

internal class KeyboardIndicator(
    private val service: AccessibilityService,
    private val dictation: OverlayDictation
) {
    private val control = SurfaceControl.Builder().setName("Voice")
        .setBufferSize(SIZE, SIZE).setFormat(PixelFormat.RGBA_8888).build()
    private val surface = Surface(control)
    private var badge = DictationBadge(service.resources.configuration.isNightModeActive)
    private var level = 0f
    private val animator = ValueAnimator.ofFloat(0f, 1f).apply {
        repeatCount = ValueAnimator.INFINITE
        interpolator = LinearInterpolator()
        addUpdateListener {
            try {
                if (drawn == DictationState.Recording) {
                    val peak = dictation.level
                    if (peak == 0f && level == 0f) return@addUpdateListener
                    level += (peak - level) * if (peak > level) .4f else .14f
                    if (level < .01f) level = 0f
                }
                draw(it.animatedFraction)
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
        val dark = service.resources.configuration.isNightModeActive
        if (badge.dark != dark) {
            badge = DictationBadge(dark)
            if (drawn == state) draw(animator.animatedFraction)
        }
        if (drawn != state) {
            animator.cancel()
            drawn = state
            val animate = ValueAnimator.areAnimatorsEnabled()
            level = if (animate) 0f else .75f
            draw(0f)
            if (animate) {
                animator.duration = if (state == DictationState.Shortening) 2000L else 1200L
                animator.start()
            }
        }
        val scale = frame.width().toFloat() / SIZE
        SurfaceControl.Transaction().use {
            it.setPosition(control, (frame.left - origin.left).toFloat(), (frame.top - origin.top).toFloat())
                .setScale(control, scale, scale).setLayer(control, 1).setVisibility(control, true).apply()
        }
    }

    fun hide() {
        animator.cancel()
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

    private fun draw(phase: Float) {
        val canvas = surface.lockCanvas(null)
        try {
            canvas.drawColor(Color.TRANSPARENT, PorterDuff.Mode.CLEAR)
            badge.draw(canvas, drawn, canvas.width.toFloat(), phase, level)
        } finally {
            surface.unlockCanvasAndPost(canvas)
        }
    }
}
