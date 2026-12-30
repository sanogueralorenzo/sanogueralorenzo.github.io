package com.sanogueralorenzo.voice.overlay

import android.content.Context
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration

internal fun createOverlayMic(context: Context, dictation: OverlayDictation): View = object : View(context) {
    private val slop = ViewConfiguration.get(context).scaledTouchSlop
    private var starting = false

    init {
        isClickable = true
        isHapticFeedbackEnabled = false
        setOnLongClickListener {
            dictation.stop(shorten = true)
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
            if (starting) performClick()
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
