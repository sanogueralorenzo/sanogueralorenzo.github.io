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
import kotlin.math.abs

private const val SIZE = 144
private const val SAMPLE_MS = 90L

internal class KeyboardIndicator(
    private val service: AccessibilityService,
    private val dictation: OverlayDictation
) {
    private val control = SurfaceControl.Builder().setName("Voice")
        .setBufferSize(SIZE, SIZE).setFormat(PixelFormat.RGBA_8888).build()
    private val surface = Surface(control)
    private var badge = DictationBadge(service.resources.configuration.isNightModeActive)
    private val peaks = FloatArray(5)
    private val levels = FloatArray(peaks.size)
    private var lastSample = 0L
    private val animator = ValueAnimator.ofFloat(0f, 1f).apply {
        interpolator = LinearInterpolator()
        addUpdateListener {
            try {
                if (drawn == DictationState.Recording && !advanceWaveform(it.currentPlayTime)) return@addUpdateListener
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
            if (state == DictationState.Recording) {
                peaks.fill(0f)
                levels.fill(0f)
                lastSample = 0L
            }
            val starting = state == DictationState.Starting
            draw(if (starting && !animate) 1f else 0f)
            if (animate) {
                animator.repeatCount = if (starting) 0 else ValueAnimator.INFINITE
                animator.duration = when (state) {
                    DictationState.Starting -> 140L
                    DictationState.Shortening -> 2000L
                    else -> 1200L
                }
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

    private fun advanceWaveform(time: Long): Boolean {
        val sample = time / SAMPLE_MS
        if (sample != lastSample) {
            peaks.copyInto(peaks, startIndex = 1)
            lastSample = sample
        }
        peaks[peaks.lastIndex] = dictation.level
        var changed = false
        for (i in levels.indices) {
            val delta = peaks[i] - levels[i]
            if (delta == 0f) continue
            levels[i] = if (abs(delta) < .01f) peaks[i] else levels[i] + delta * .35f
            changed = true
        }
        return changed
    }

    private fun draw(phase: Float) {
        val canvas = surface.lockCanvas(null)
        try {
            canvas.drawColor(Color.TRANSPARENT, PorterDuff.Mode.CLEAR)
            badge.draw(canvas, drawn, canvas.width.toFloat(), phase, levels)
        } finally {
            surface.unlockCanvasAndPost(canvas)
        }
    }
}
