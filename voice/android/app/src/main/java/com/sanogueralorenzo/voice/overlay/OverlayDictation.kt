package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.widget.Toast
import com.sanogueralorenzo.voice.account.SignInError
import com.sanogueralorenzo.voice.dictation.DictationError
import com.sanogueralorenzo.voice.dictation.Recording
import com.sanogueralorenzo.voice.dictation.VoiceApi
import com.sanogueralorenzo.voice.network.HttpError
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

internal class OverlayDictation(
    private val service: AccessibilityService,
    private val api: VoiceApi,
    private val scope: CoroutineScope,
    private val update: () -> Unit
) {
    private data class Capture(val mic: Recording, val target: AccessibilityEditor.Target)

    private val editor = AccessibilityEditor(service)
    private val foreground = OverlayRecordingForeground(service)
    private var capture: Capture? = null
    private var processing: Job? = null

    val recording get() = capture != null
    val description get() = when {
        recording -> "Finish dictation. Hold to shorten."
        processing != null -> "Cancel dictation"
        else -> "Voice dictation"
    }

    fun tap() {
        when {
            processing != null -> cancel()
            recording -> finish(shorten = false)
            else -> start()
        }
    }

    fun shorten() = finish(shorten = true)

    private fun start() {
        val field = editor.capture() ?: return notifyUser("Select a non-private text field first.")
        try {
            foreground.start()
            val mic = Recording.start(service, onFailure = {
                cancel()
                notifyUser("Recording interrupted.")
            }, onLimit = { finish(shorten = false) })
            capture = Capture(mic, field)
        } catch (_: Exception) {
            foreground.stop()
            notifyUser("Couldn’t start recording. Check microphone access.")
        }
        update()
    }

    private fun finish(shorten: Boolean) {
        val (mic, field) = capture ?: return
        capture = null
        processing = scope.launch(start = CoroutineStart.UNDISPATCHED) {
            try {
                val audio = try {
                    withContext(NonCancellable + Dispatchers.IO) { mic.finish() }
                } finally {
                    foreground.stop()
                }
                ensureActive()
                val result = api.transcribe(audio, shorten)
                ensureActive()
                if (!field.insert(result)) notifyUser("Text field changed. Dictation wasn’t inserted.")
            } catch (error: CancellationException) {
                throw error
            } catch (error: Exception) {
                ensureActive()
                notifyUser(error.userMessage())
            } finally {
                processing = null
                update()
            }
        }
        update()
    }

    fun cancel() {
        processing?.cancel()
        val current = capture ?: return
        capture = null
        current.mic.close()
        foreground.stop()
        update()
    }

    private fun Exception.userMessage(): String = when (this) {
        is SignInError -> reason
        is DictationError -> reason
        is HttpError -> when (status) {
            401 -> "Sign in again in Voice."
            403, 404 -> "Check ChatGPT plan access for audio."
            429 -> "ChatGPT usage limit reached. Try again later."
            else -> "ChatGPT couldn’t transcribe this recording."
        }
        else -> "Dictation failed. Check your connection and try again."
    }

    private fun notifyUser(message: String) = Toast.makeText(service, message, Toast.LENGTH_SHORT).show()
}
