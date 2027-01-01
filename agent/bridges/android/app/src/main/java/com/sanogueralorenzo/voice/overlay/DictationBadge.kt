package com.sanogueralorenzo.voice.overlay

import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import androidx.core.graphics.withScale
import kotlin.math.PI
import kotlin.math.sin

internal const val PULSE_MS = 375L
private const val CHARCOAL = 0xFF141B25.toInt()

private val previewLevels = floatArrayOf(.25f, .9f, .45f, .7f, .2f)

internal class DictationBadge(val dark: Boolean) {
    private val background = if (dark) Color.WHITE else CHARCOAL
    private val foreground = if (dark) CHARCOAL else Color.WHITE
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND }

    fun draw(
        canvas: Canvas,
        state: DictationState,
        size: Float,
        phase: Float = 0f,
        levels: FloatArray = previewLevels
    ) = canvas.withScale(size / 36f, size / 36f) {
        if (state == DictationState.Idle) return@withScale
        paint.color = background
        drawCircle(18f, 18f, 18f, paint)
        paint.color = foreground
        when (state) {
            DictationState.Starting, DictationState.Recording -> waveform(levels, phase, state == DictationState.Starting)
            DictationState.Transcribing -> dots(phase)
            DictationState.Shortening -> shorten(phase)
            DictationState.Idle -> Unit
        }
    }

    private fun Canvas.waveform(levels: FloatArray, phase: Float, starting: Boolean) {
        paint.strokeWidth = 2.85f
        levels.forEachIndexed { index, level ->
            val x = 9f + index * 4.5f
            val base = if (starting) .16f else level
            val height = 9f * maxOf(base, pulse(phase, index))
            if (height == 0f) drawCircle(x, 18f, paint.strokeWidth / 2f, paint)
            else drawLine(x, 18f - height, x, 18f + height, paint)
        }
    }

    private fun pulse(phase: Float, index: Int): Float {
        if (phase >= 1f) return 0f
        val time = phase * PULSE_MS - index * 27.5f
        return ease(time / 90f) - ease((time - 115f) / 150f)
    }

    private fun Canvas.dots(phase: Float) {
        repeat(3) { index ->
            val progress = ((phase - index * .1125f) / .475f).coerceIn(0f, 1f)
            val bounce = sin(PI * progress).toFloat()
            drawCircle(10.8f + index * 7.2f, 18f - 2.6f * bounce * bounce, 2.12f, paint)
        }
    }

    private fun Canvas.shorten(phase: Float) {
        val shrink = ease((phase - .075f) / .31f) - ease((phase - .775f) / .225f)
        val inset = 2.5f * shrink
        paint.strokeWidth = 2.6f
        drawLine(9.5f + inset, 12.5f, 26.5f - inset, 12.5f, paint)
        drawLine(9.5f + inset, 18f, 24f - inset, 18f, paint)
        drawLine(9.5f + inset, 23.5f, 20f - inset, 23.5f, paint)
    }

    private fun ease(value: Float): Float {
        val t = value.coerceIn(0f, 1f)
        return t * t * (3f - 2f * t)
    }
}
