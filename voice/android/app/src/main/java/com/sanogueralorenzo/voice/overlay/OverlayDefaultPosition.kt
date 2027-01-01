package com.sanogueralorenzo.voice.overlay

import kotlin.math.roundToInt

internal object OverlayDefaultPosition {
    private data class Placement(val rightDp: Float, val topDp: Float, val fallbackTopRatio: Float)

    private val portrait = Placement(rightDp = 6f, topDp = 4.5f, fallbackTopRatio = 0.64f)
    private val landscape = Placement(rightDp = 9f, topDp = 1.5f, fallbackTopRatio = 0.479f)

    fun calculate(
        displayWidthPx: Int,
        displayHeightPx: Int,
        keyboardTopPx: Int?,
        bubbleSizePx: Int,
        density: Float,
        cutoutRightPx: Int = 0
    ): Pair<Int, Int> {
        val width = displayWidthPx.coerceAtLeast(0)
        val height = displayHeightPx.coerceAtLeast(0)
        val size = bubbleSizePx.coerceAtLeast(1)
        val placement = if (width > height) landscape else portrait
        val keyboardTop = keyboardTopPx?.takeIf { it in 1 until height }
            ?: (height * placement.fallbackTopRatio).roundToInt()
        val right = width - cutoutRightPx.coerceIn(0, width)
        val x = right - size - (placement.rightDp * density).roundToInt()
        val y = keyboardTop + (placement.topDp * density).roundToInt()
        return x.coerceAtLeast(0) to y.coerceIn(0, (height - size).coerceAtLeast(0))
    }
}
