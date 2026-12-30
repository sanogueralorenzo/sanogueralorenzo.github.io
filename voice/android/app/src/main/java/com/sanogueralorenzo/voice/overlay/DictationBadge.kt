package com.sanogueralorenzo.voice.overlay

import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import androidx.core.graphics.withScale

internal class DictationBadge {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND }

    fun draw(
        canvas: Canvas,
        state: DictationState,
        size: Float,
        angle: Float = 0f
    ) = canvas.withScale(size / 36f, size / 36f) {
        paint.style = Paint.Style.FILL
        paint.color = when (state) {
            DictationState.Recording -> 0xFFD51E47.toInt()
            DictationState.Transcribing -> 0xFF364EDC.toInt()
            DictationState.Shortening -> 0xFF00786B.toInt()
            DictationState.Idle -> return@withScale
        }
        drawCircle(18f, 18f, 18f, paint)
        paint.style = Paint.Style.STROKE
        paint.color = Color.WHITE
        if (state == DictationState.Recording) {
            paint.strokeWidth = 2.8f
            drawLine(9f, 16f, 9f, 20f, paint)
            drawLine(13.5f, 12f, 13.5f, 24f, paint)
            drawLine(18f, 9f, 18f, 27f, paint)
            drawLine(22.5f, 14f, 22.5f, 22f, paint)
            drawLine(27f, 16f, 27f, 20f, paint)
            return@withScale
        }

        paint.strokeWidth = 2f
        paint.alpha = 60
        drawCircle(18f, 18f, 15f, paint)
        paint.alpha = 255
        drawArc(3f, 3f, 33f, 33f, angle - 90f, 100f, false, paint)
        paint.strokeWidth = 2.5f
        if (state == DictationState.Transcribing) {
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
