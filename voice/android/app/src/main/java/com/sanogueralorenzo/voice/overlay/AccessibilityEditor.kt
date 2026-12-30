package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.os.Build
import android.os.Bundle
import android.view.accessibility.AccessibilityNodeInfo
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

internal class AccessibilityEditor(private val service: AccessibilityService) {
    private fun focused() = service.rootInActiveWindow
        ?.findFocus(AccessibilityNodeInfo.FOCUS_INPUT)
        ?.takeIf { it.isEditable && it.isEnabled && !it.isPassword }

    fun capture(): Target? = focused()?.let { Target(it) }

    inner class Target internal constructor(private val field: AccessibilityNodeInfo) {
        private val original = field.text?.toString().orEmpty()
        private val start = field.textSelectionStart
        private val end = field.textSelectionEnd

        private fun unchanged() = focused()?.takeIf {
            it == field && it.windowId == field.windowId &&
                it.text?.toString().orEmpty() == original &&
                it.textSelectionStart == start && it.textSelectionEnd == end
        }

        suspend fun insert(transcript: String): Boolean {
            val node = unchanged() ?: return false
            val isHint = Build.VERSION.SDK_INT >= 26 && node.isShowingHintText
            val source = if (isHint) "" else original
            val from = minOf(start, end).takeIf { it in 0..source.length } ?: source.length
            val to = maxOf(start, end).takeIf { it in from..source.length } ?: source.length
            val prefix = if (from > 0 && !source[from - 1].isWhitespace()) " " else ""
            val suffix = if (to < source.length && source[to].isLetterOrDigit()) " " else ""
            val text = prefix + transcript + suffix
            if (Build.VERSION.SDK_INT >= 33) {
                val connection = service.inputMethod?.currentInputConnection
                if (connection != null) {
                    val available = withContext(Dispatchers.IO) { connection.getSurroundingText(0, 0, 0) != null }
                    if (unchanged() == null) return false
                    if (available) {
                        connection.commitText(text, 1, null)
                        return true
                    }
                }
            }
            if (source.isNotEmpty() && (start !in 0..source.length || end !in 0..source.length)) return false
            val value = source.replaceRange(from, to, text)
            val inserted = node.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, Bundle().apply {
                putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, value)
            })
            if (inserted) {
                val cursor = from + text.length
                node.performAction(AccessibilityNodeInfo.ACTION_SET_SELECTION, Bundle().apply {
                    putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, cursor)
                    putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, cursor)
                })
            }
            return inserted
        }
    }
}
