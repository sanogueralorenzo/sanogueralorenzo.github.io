package com.sanogueralorenzo.voice.dictation

import android.animation.ValueAnimator
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.view.animation.LinearInterpolator
import androidx.core.graphics.withScale
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.sin

private const val CHARCOAL = 0xFF141B25.toInt()

internal enum class VoiceIcon { Preparing, Listening, Dictate, Shorten, Task }

internal class VoiceIndicator(private val level: () -> Float, private val redraw: () -> Unit) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND }
    private val peaks = FloatArray(4)
    private val levels = FloatArray(4)
    private var sample = 0L
    private var elapsed = 0L
    private var icon: VoiceIcon? = null
    private var dark = false
    private val animator = ValueAnimator.ofFloat(0f, 1f).apply {
        interpolator = LinearInterpolator()
        repeatCount = ValueAnimator.INFINITE
        duration = 1200L
        addUpdateListener {
            val time = it.currentPlayTime
            if (icon == VoiceIcon.Listening && !advance(time) && elapsed >= 150) return@addUpdateListener
            elapsed = time
            try {
                redraw()
            } catch (_: RuntimeException) {
                cancel()
            }
        }
    }

    fun show(next: VoiceIcon, night: Boolean) {
        if (icon == next) {
            if (dark != night) {
                dark = night
                redraw()
            }
            return
        }
        stop()
        icon = next
        dark = night
        val animate = ValueAnimator.areAnimatorsEnabled() && next != VoiceIcon.Preparing
        elapsed = if (animate) 0L else when (next) {
            VoiceIcon.Listening -> 150L
            VoiceIcon.Shorten -> 350L
            else -> 0L
        }
        redraw()
        if (animate) animator.start()
    }

    fun stop() {
        animator.cancel()
        icon = null
        peaks.fill(0f)
        levels.fill(0f)
        sample = 0
    }

    private fun advance(time: Long): Boolean {
        val next = time / 63
        if (sample != next) {
            peaks.copyInto(peaks, startIndex = 1)
            sample = next
        }
        peaks[peaks.lastIndex] = level()
        var changed = false
        for (i in levels.indices) {
            val delta = peaks[i] - levels[i]
            if (delta == 0f) continue
            levels[i] = if (abs(delta) < .01f) peaks[i] else levels[i] + delta * .35f
            changed = true
        }
        return changed
    }

    fun draw(canvas: Canvas, size: Float) = canvas.withScale(size / 36f, size / 36f) {
        val current = icon ?: return@withScale
        val background = if (dark) Color.WHITE else CHARCOAL
        paint.color = background
        drawCircle(18f, 18f, 18f, paint)
        paint.color = if (dark) CHARCOAL else Color.WHITE
        when (current) {
            VoiceIcon.Preparing -> Unit
            VoiceIcon.Listening -> waveform()
            VoiceIcon.Dictate -> repeat(3) { i ->
                val bounce = wave(i, .1125f, .475f)
                drawCircle(10.8f + i * 7.2f, 18f - 2.6f * bounce, 2.12f, paint)
            }
            VoiceIcon.Shorten -> shorten()
            VoiceIcon.Task -> {
                drawPath(bubble, paint)
                paint.color = background
                repeat(3) { i ->
                    paint.alpha = (255 * (.44f + .56f * wave(i, .135f, .46f))).toInt()
                    drawCircle(13.25f + i * 4.75f, 17.15f, 1.5f, paint)
                }
            }
        }
    }

    private fun Canvas.waveform() {
        val reveal = ease(elapsed / 150f)
        paint.alpha = (255 * reveal).toInt()
        levels.forEachIndexed { i, level ->
            val x = 9.75f + i * 5.5f
            val half = reveal * (3f + level * 6f)
            drawRoundRect(x - 1.5f, 18f - half, x + 1.5f, 18f + half, 1.5f, 1.5f, paint)
        }
    }

    private fun Canvas.shorten() {
        val inset = 2.5f * ease(elapsed / 350f)
        val pulse = sin(PI * (elapsed - 350).coerceAtLeast(0) / 1600).toFloat()
        paint.alpha = (255 * (1f - .32f * pulse * pulse)).toInt()
        paint.strokeWidth = 2.6f
        drawLine(9.5f + inset, 12.5f, 26.5f - inset, 12.5f, paint)
        drawLine(9.5f + inset, 18f, 24f - inset, 18f, paint)
        drawLine(9.5f + inset, 23.5f, 20f - inset, 23.5f, paint)
    }

    private fun wave(index: Int, delay: Float, duration: Float): Float {
        val phase = (elapsed % 1200) / 1200f
        val value = sin(PI * ((phase - index * delay) / duration).coerceIn(0f, 1f)).toFloat()
        return value * value
    }

    private fun ease(value: Float): Float {
        val t = value.coerceIn(0f, 1f)
        return t * t * (3f - 2f * t)
    }

    private companion object {
        val bubble = Path().apply {
            addRoundRect(7.7f, 9.7f, 28.3f, 24.2f, 6.5f, 6.5f, Path.Direction.CW)
            moveTo(11.7f, 22f)
            lineTo(19f, 22f)
            lineTo(10.6f, 27.5f)
            close()
        }
    }
}
