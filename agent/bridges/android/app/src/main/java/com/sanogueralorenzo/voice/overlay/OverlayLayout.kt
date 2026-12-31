package com.sanogueralorenzo.voice.overlay

import android.graphics.Rect
import kotlin.math.roundToInt

internal data class OverlayLayout(
    val width: Int,
    val height: Int,
    val keyboardTop: Int?,
    val density: Float,
    val cutoutRight: Int
) {
    val landscape get() = width > height

    fun config(positions: OverlayPositions) = if (landscape) positions.landscape else positions.portrait

    fun frame(config: OverlayConfig): Rect {
        val size = px(config.sizeDp)
        val (x, y) = config.position ?: OverlayDefaultPosition.calculate(
            width, height, keyboardTop, size, density, cutoutRight
        )
        return constrained(x, y, size)
    }

    fun constrained(x: Int, y: Int, size: Int): Rect {
        val left = x.coerceIn(0, (width - size).coerceAtLeast(0))
        val top = y.coerceIn(0, (height - size).coerceAtLeast(0))
        return Rect(left, top, left + size, top + size)
    }

    fun nudge(config: OverlayConfig, dx: Int, dy: Int): OverlayConfig {
        val current = frame(config)
        val next = constrained(current.left + px(dx), current.top + px(dy), current.width())
        return config.copy(position = next.left to next.top)
    }

    fun resize(config: OverlayConfig, delta: Int): OverlayConfig {
        val size = (config.sizeDp + delta).coerceIn(32, 96)
        if (config.position == null || size == config.sizeDp) return config.copy(sizeDp = size)
        val current = frame(config)
        val next = constrained(current.centerX() - px(size) / 2, current.centerY() - px(size) / 2, px(size))
        return OverlayConfig(size, next.left to next.top)
    }

    private fun px(dp: Int) = (dp * density).roundToInt()
}
