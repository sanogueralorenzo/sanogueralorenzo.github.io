package com.sanogueralorenzo.voice.overlay

import android.graphics.PixelFormat
import android.graphics.Rect
import android.os.Build
import android.os.IBinder
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import android.view.WindowManager.LayoutParams

internal class OverlayWindow(val view: View, type: Int, parent: IBinder? = null) {
    private val manager = requireNotNull(view.context.getSystemService(WindowManager::class.java))
    private val params = LayoutParams(
        type,
        LayoutParams.FLAG_NOT_FOCUSABLE or LayoutParams.FLAG_LAYOUT_IN_SCREEN or LayoutParams.FLAG_LAYOUT_NO_LIMITS,
        PixelFormat.TRANSLUCENT
    ).apply {
        token = parent
        gravity = Gravity.TOP or Gravity.LEFT
        if (Build.VERSION.SDK_INT >= 30) {
            setFitInsetsTypes(0)
            layoutInDisplayCutoutMode = LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
        }
    }

    fun show(frame: Rect) {
        val attached = view.parent != null
        if (attached && params.x == frame.left && params.y == frame.top && params.width == frame.width()) return
        params.x = frame.left
        params.y = frame.top
        params.width = frame.width()
        params.height = frame.height()
        if (attached) manager.updateViewLayout(view, params) else manager.addView(view, params)
    }

    fun hide() {
        if (view.parent != null) manager.removeViewImmediate(view)
    }
}
