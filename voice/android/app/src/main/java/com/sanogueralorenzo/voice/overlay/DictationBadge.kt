package com.sanogueralorenzo.voice.overlay

import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import androidx.core.graphics.withScale
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.sin

private const val CHARCOAL = 0xFF141B25.toInt()

internal class DictationBadge(val dark: Boolean) {
    private val background = if (dark) Color.WHITE else CHARCOAL
    private val foreground = if (dark) CHARCOAL else Color.WHITE
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND }
    private val sparkle = Path().apply {
        moveTo(0f, -1f)
        cubicTo(.16f, -.3f, .3f, -.16f, 1f, 0f)
        cubicTo(.3f, .16f, .16f, .3f, 0f, 1f)
        cubicTo(-.16f, .3f, -.3f, .16f, -1f, 0f)
        cubicTo(-.3f, -.16f, -.16f, -.3f, 0f, -1f)
        close()
    }

    fun draw(
        canvas: Canvas,
        state: DictationState,
        size: Float,
        phase: Float = 0f,
        level: Float = .75f
    ) = canvas.withScale(size / 36f, size / 36f) {
        if (state == DictationState.Idle) return@withScale
        paint.color = background
        drawCircle(18f, 18f, 18f, paint)
        paint.color = foreground
        when (state) {
            DictationState.Recording -> waveform(level, phase)
            DictationState.Transcribing -> dots(phase)
            DictationState.Shortening -> shorten(phase)
            DictationState.Idle -> Unit
        }
    }

    private fun Canvas.waveform(level: Float, phase: Float) {
        paint.strokeWidth = 2.85f
        val ripple = sin(phase * 6 * PI).toFloat() * level
        bar(9f, 1f + 2.6f * level - ripple)
        bar(13.5f, 2f + 5.6f * level + ripple)
        bar(18f, 3f + 6.6f * level)
        bar(22.5f, 2f + 5.1f * level - ripple)
        bar(27f, 1f + 2.5f * level + ripple)
    }

    private fun Canvas.bar(x: Float, height: Float) = drawLine(x, 18f - height, x, 18f + height, paint)

    private fun Canvas.dots(phase: Float) {
        repeat(3) { index ->
            val progress = ((phase - index * .1125f) / .475f).coerceIn(0f, 1f)
            val bounce = sin(PI * progress).toFloat()
            drawCircle(10.8f + index * 7.2f, 18f - 2.6f * bounce * bounce, 2.12f, paint)
        }
    }

    private fun Canvas.shorten(phase: Float) {
        val shrink = ease((phase - .075f) / .31f) - ease((phase - .775f) / .225f)
        paint.strokeWidth = 2.6f
        drawLine(9f, 13f, 18.3f - 2.2f * shrink, 13f, paint)
        drawLine(9f, 18.5f, 26f - 4.7f * shrink, 18.5f, paint)
        drawLine(9f, 24f, 21f - 5.1f * shrink, 24f, paint)
        val radius = 4.4f + 1.7f * ease(1f - abs(phase - .38f) / .32f)
        translate(24.8f, 11f)
        scale(radius, radius)
        drawPath(sparkle, paint)
    }

    private fun ease(value: Float): Float {
        val t = value.coerceIn(0f, 1f)
        return t * t * (3f - 2f * t)
    }
}
