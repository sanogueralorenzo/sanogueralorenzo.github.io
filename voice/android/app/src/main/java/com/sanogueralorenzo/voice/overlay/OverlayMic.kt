package com.sanogueralorenzo.voice.overlay

import android.content.Context
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration

private const val HOLD_MS = 150L
private enum class Press { START, FINISH }

internal fun createOverlayMic(context: Context, dictation: OverlayDictation): View = object : View(context) {
    private val slop = ViewConfiguration.get(context).scaledTouchSlop
    private val shorten = Runnable { finish(true) }
    private var press: Press? = null

    init {
        isClickable = true
        isHapticFeedbackEnabled = false
        setOnLongClickListener {
            dictation.shorten()
            true
        }
    }

    override fun performClick(): Boolean {
        super.performClick()
        dictation.tap()
        return true
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                if (dictation.recording) {
                    press = Press.FINISH
                    handler.postAtTime(shorten, event.downTime + HOLD_MS)
                } else {
                    performClick()
                    if (dictation.recording) press = Press.START
                }
            }
            MotionEvent.ACTION_MOVE -> {
                if (event.x < -slop || event.x >= width + slop ||
                    event.y < -slop || event.y >= height + slop
                ) cancelPress()
            }
            MotionEvent.ACTION_UP -> finish(event.eventTime - event.downTime >= HOLD_MS)
            MotionEvent.ACTION_CANCEL, MotionEvent.ACTION_POINTER_DOWN -> cancelPress()
        }
        return true
    }

    private fun finish(held: Boolean) {
        removeCallbacks(shorten)
        val finishing = press == Press.FINISH
        press = null
        if (!finishing || !dictation.recording) return
        if (held) performLongClick() else performClick()
    }

    private fun cancelPress() {
        removeCallbacks(shorten)
        if (press == Press.START) dictation.cancel()
        press = null
    }

    override fun onDetachedFromWindow() {
        cancelPress()
        super.onDetachedFromWindow()
    }
}
