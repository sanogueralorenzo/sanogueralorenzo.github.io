package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.PixelFormat
import android.graphics.PorterDuff
import android.graphics.Rect
import android.view.Surface
import android.view.SurfaceControl
import androidx.annotation.RequiresApi

private const val SIZE = 144

@RequiresApi(34)
internal class KeyboardIndicator(private val service: AccessibilityService) {
    private val control = SurfaceControl.Builder().setName("Voice")
        .setBufferSize(SIZE, SIZE).setFormat(PixelFormat.RGBA_8888).build()
    private val surface = Surface(control)
    private var windowId: Int? = null
    private var drawn = DictationState.Idle

    fun show(id: Int, frame: Rect, state: DictationState) {
        if (windowId != id) {
            service.attachAccessibilityOverlayToWindow(id, control)
            windowId = id
        }
        if (drawn != state) {
            val canvas = surface.lockCanvas(null)
            try {
                canvas.drawBadge(state)
            } finally {
                surface.unlockCanvasAndPost(canvas)
            }
            drawn = state
        }
        val scale = frame.width().toFloat() / SIZE
        SurfaceControl.Transaction().use {
            it.setPosition(control, frame.left.toFloat(), frame.top.toFloat())
                .setScale(control, scale, scale).setLayer(control, 1).setVisibility(control, true).apply()
        }
    }

    fun hide() {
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

    private fun Canvas.drawBadge(state: DictationState) {
        drawColor(Color.TRANSPARENT, PorterDuff.Mode.CLEAR)
        scale(width / 36f, height / 36f)
        val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = when (state) {
                DictationState.Recording -> 0xFFCE304A.toInt()
                DictationState.Transcribing -> 0xFF305BD6.toInt()
                DictationState.Shortening -> 0xFF087D71.toInt()
                DictationState.Idle -> return
            }
        }
        drawCircle(18f, 18f, 18f, paint)
        paint.color = Color.WHITE
        paint.strokeWidth = 2.5f
        paint.strokeCap = Paint.Cap.ROUND
        when (state) {
            DictationState.Recording -> listOf(3f, 6f, 4f, 7f, 3f).forEachIndexed { index, half ->
                val x = 10f + index * 4
                drawLine(x, 18f - half, x, 18f + half, paint)
            }
            DictationState.Transcribing -> for (x in 12..24 step 6) drawCircle(x.toFloat(), 18f, 1.8f, paint)
            DictationState.Shortening -> {
                drawLine(10f, 13f, 26f, 13f, paint)
                drawLine(13f, 18f, 23f, 18f, paint)
                drawLine(16f, 23f, 20f, 23f, paint)
            }
            DictationState.Idle -> Unit
        }
    }
}
