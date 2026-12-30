package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.animation.ValueAnimator
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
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
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND }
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
            canvas.drawBadge(angle)
        } finally {
            surface.unlockCanvasAndPost(canvas)
        }
    }

    private fun Canvas.drawBadge(angle: Float) {
        drawColor(Color.TRANSPARENT, PorterDuff.Mode.CLEAR)
        scale(width / 36f, height / 36f)
        paint.style = Paint.Style.FILL
        paint.color = when (drawn) {
            DictationState.Recording -> 0xFFD51E47.toInt()
            DictationState.Transcribing -> 0xFF364EDC.toInt()
            DictationState.Shortening -> 0xFF00786B.toInt()
            DictationState.Idle -> return
        }
        drawCircle(18f, 18f, 18f, paint)
        paint.style = Paint.Style.STROKE
        paint.color = Color.WHITE
        if (drawn == DictationState.Recording) {
            paint.strokeWidth = 2.8f
            drawLine(9f, 16f, 9f, 20f, paint)
            drawLine(13.5f, 12f, 13.5f, 24f, paint)
            drawLine(18f, 9f, 18f, 27f, paint)
            drawLine(22.5f, 14f, 22.5f, 22f, paint)
            drawLine(27f, 16f, 27f, 20f, paint)
            return
        }

        paint.strokeWidth = 2f
        paint.alpha = 60
        drawCircle(18f, 18f, 15f, paint)
        paint.alpha = 255
        drawArc(3f, 3f, 33f, 33f, angle - 90f, 100f, false, paint)
        paint.strokeWidth = 2.5f
        if (drawn == DictationState.Transcribing) {
            drawLine(11f, 13f, 25f, 13f, paint)
            drawLine(11f, 18f, 25f, 18f, paint)
            drawLine(11f, 23f, 19f, 23f, paint)
        } else {
            drawLine(14f, 10f, 18f, 13.5f, paint)
            drawLine(18f, 13.5f, 22f, 10f, paint)
            drawLine(10f, 18f, 26f, 18f, paint)
            drawLine(14f, 26f, 18f, 22.5f, paint)
            drawLine(18f, 22.5f, 22f, 26f, paint)
        }
    }
}
