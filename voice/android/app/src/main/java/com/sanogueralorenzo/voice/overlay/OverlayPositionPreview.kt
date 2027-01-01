package com.sanogueralorenzo.voice.overlay

import android.graphics.Color
import android.graphics.Rect
import android.graphics.drawable.GradientDrawable
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.WindowManager.LayoutParams
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalView
import kotlin.math.abs
import kotlin.math.roundToInt

@Composable
internal fun OverlayPositionPreview(
    config: OverlayConfig,
    layout: OverlayLayout,
    onDrop: (Pair<Int, Int>) -> Unit
) {
    val host = LocalView.current
    val dark = isSystemInDarkTheme()
    val window = remember(host, dark) {
        val dot = View(host.context).apply {
            background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL
                setColor(if (dark) Color.WHITE else Color.BLACK)
                setStroke((2 * layout.density).roundToInt(), Color.rgb(27, 31, 35))
            }
            elevation = 10 * layout.density
        }
        OverlayWindow(dot, LayoutParams.TYPE_APPLICATION_SUB_PANEL, host.applicationWindowToken)
    }
    DisposableEffect(window) {
        onDispose { window.hide() }
    }
    val frame = layout.frame(config)
    DisposableEffect(window, layout, frame) {
        window.show(frame)
        window.enableDrag(layout, frame, onDrop)
        onDispose { window.view.setOnTouchListener(null) }
    }
}

private fun OverlayWindow.enableDrag(layout: OverlayLayout, origin: Rect, onDrop: (Pair<Int, Int>) -> Unit) {
    val slop = ViewConfiguration.get(view.context).scaledTouchSlop
    var startX = 0f
    var startY = 0f
    var dragged: Rect? = null
    view.setOnTouchListener { dot, event ->
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                startX = event.rawX
                startY = event.rawY
                dragged = null
            }
            MotionEvent.ACTION_MOVE -> {
                val dx = (event.rawX - startX).roundToInt()
                val dy = (event.rawY - startY).roundToInt()
                if (dragged != null || abs(dx) > slop || abs(dy) > slop) {
                    dragged = layout.constrained(origin.left + dx, origin.top + dy, origin.width()).also(::show)
                }
            }
            MotionEvent.ACTION_UP -> {
                val end = dragged
                if (end == null) dot.performClick() else onDrop(end.left to end.top)
            }
            MotionEvent.ACTION_CANCEL -> show(origin)
        }
        true
    }
}
