package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.widget.Toast
import com.sanogueralorenzo.voice.account.SignInError
import com.sanogueralorenzo.voice.dictation.DictationError
import com.sanogueralorenzo.voice.dictation.record
import com.sanogueralorenzo.voice.dictation.VoiceApi
import com.sanogueralorenzo.voice.network.HttpError
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch

internal enum class DictationState(val description: String) {
    Idle("Voice dictation"),
    Recording("Finish dictation. Hold to shorten."),
    Transcribing("Cancel transcription"),
    Shortening("Cancel shortening")
}

internal class OverlayDictation(
    private val service: AccessibilityService,
    private val api: VoiceApi,
    private val scope: CoroutineScope,
    private val update: () -> Unit
) {
    private val editor = AccessibilityEditor(service)
    private val foreground = OverlayRecordingForeground(service)
    private var finish: CompletableDeferred<Boolean>? = null
    private var session: Job? = null

    var state = DictationState.Idle
        private set
    val recording get() = finish?.isCompleted == false

    fun tap() {
        when {
            recording -> finish?.complete(false)
            session != null -> cancel()
            else -> start()
        }
    }

    fun shorten() {
        finish?.complete(true)
    }

    fun cancel() {
        session?.cancel()
    }

    private fun start() {
        val request = CompletableDeferred<Boolean>()
        finish = request
        state = DictationState.Recording
        session = scope.launch(start = CoroutineStart.UNDISPATCHED) {
            try {
                val field = editor.capture() ?: return@launch notifyUser("Select a non-private text field first.")
                val clip = try {
                    foreground.start()
                    record(service, request)
                } catch (error: CancellationException) {
                    throw error
                } catch (error: DictationError) {
                    throw error
                } catch (_: Exception) {
                    throw DictationError("Couldn’t record audio. Check microphone access and try again.")
                } finally {
                    foreground.stop()
                }
                state = if (clip.shorten) DictationState.Shortening else DictationState.Transcribing
                update()
                val result = api.transcribe(clip.audio, clip.shorten)
                ensureActive()
                if (!field.insert(result)) notifyUser("Text field changed. Dictation wasn’t inserted.")
            } catch (error: CancellationException) {
                throw error
            } catch (error: Exception) {
                ensureActive()
                notifyUser(error.userMessage())
            } finally {
                state = DictationState.Idle
                finish = null
                session = null
                update()
            }
        }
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
