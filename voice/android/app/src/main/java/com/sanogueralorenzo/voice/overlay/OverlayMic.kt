package com.sanogueralorenzo.voice.overlay

import android.content.Context
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import kotlin.math.abs

internal fun createOverlayMic(context: Context, dictation: OverlayDictation): View = object : View(context) {
    private val slop = ViewConfiguration.get(context).scaledTouchSlop
    private var starting = false
    private var canSwipe = false
    private var originX = 0f
    private var originY = 0f
    private val distance = 44 * resources.displayMetrics.density

    init {
        isClickable = true
        isHapticFeedbackEnabled = false
        setOnLongClickListener {
            canSwipe = false
            dictation.stop(Finish.Shorten)
            true
        }
    }

    override fun performClick(): Boolean {
        super.performClick()
        dictation.tap()
        return true
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (event.actionMasked == MotionEvent.ACTION_DOWN) {
            starting = dictation.state != DictationState.Recording
            canSwipe = !starting && dictation.canDelegate
            originX = event.rawX
            originY = event.rawY
            if (starting) performClick()
        }
        if (event.actionMasked == MotionEvent.ACTION_POINTER_DOWN) canSwipe = false
        if (canSwipe && event.actionMasked == MotionEvent.ACTION_UP) {
            canSwipe = false
            val rise = originY - event.rawY
            if (rise >= distance && rise > abs(event.rawX - originX)) {
                cancelLongPress()
                isPressed = false
                dictation.stop(Finish.Delegate)
                return true
            }
        }
        if (!starting) return super.onTouchEvent(event)
        when (event.actionMasked) {
            MotionEvent.ACTION_MOVE -> {
                if (event.x < -slop || event.x >= width + slop ||
                    event.y < -slop || event.y >= height + slop
                ) cancelStart()
            }
            MotionEvent.ACTION_UP -> starting = false
            MotionEvent.ACTION_CANCEL, MotionEvent.ACTION_POINTER_DOWN -> cancelStart()
        }
        return true
    }

    private fun cancelStart() {
        if (starting) dictation.cancel()
        starting = false
    }

    override fun onDetachedFromWindow() {
        cancelStart()
        super.onDetachedFromWindow()
    }
}
