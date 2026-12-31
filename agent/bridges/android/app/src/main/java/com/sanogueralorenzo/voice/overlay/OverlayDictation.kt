package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.content.Intent
import android.widget.Toast
import com.sanogueralorenzo.voice.MainActivity
import com.sanogueralorenzo.voice.delegation.AgentLink
import com.sanogueralorenzo.voice.account.SignInError
import com.sanogueralorenzo.voice.dictation.DictationError
import com.sanogueralorenzo.voice.dictation.VoiceApi
import com.sanogueralorenzo.voice.network.HttpError
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.job
import kotlinx.coroutines.launch

internal enum class DictationState(val description: String) {
    Idle("Voice dictation"),
    Starting("Starting microphone. Tap to cancel."),
    Recording("Ready to speak. Tap to finish or hold to shorten."),
    Transcribing("Cancel transcription"),
    Shortening("Cancel shortening")
}

internal enum class Finish { Insert, Shorten, Delegate }

internal class OverlayDictation(
    private val service: AccessibilityService,
    private val api: VoiceApi,
    private val agent: AgentLink,
    private val repository: OverlayRepository,
    private val scope: CoroutineScope,
    private val update: () -> Unit
) {
    val canDelegate get() = repository.swipeToDelegate.value && agent.state.value.address != null
    private val editor = AccessibilityEditor(service)
    private val foreground = OverlayRecordingForeground(service)
    private var session: Session? = null

    private class Session(val job: Job) {
        val finish = CompletableDeferred<Unit>()
        @Volatile var ready = false
        @Volatile var level = 0f
        var action = Finish.Insert
            private set

        val state get() = when {
            !ready -> DictationState.Starting
            !finish.isCompleted -> DictationState.Recording
            action == Finish.Shorten -> DictationState.Shortening
            else -> DictationState.Transcribing
        }

        fun stop(action: Finish) {
            if (finish.complete(Unit)) this.action = action
        }
    }

    val state get() = session?.state ?: DictationState.Idle
    val level get() = session?.level ?: 0f
    val capturing get() = session?.finish?.isCompleted == false

    fun tap() {
        when (state) {
            DictationState.Idle -> start()
            DictationState.Recording -> stop(Finish.Insert)
            DictationState.Starting, DictationState.Transcribing, DictationState.Shortening -> cancel()
        }
    }

    fun stop(action: Finish) {
        if (state != DictationState.Recording) return
        if (action == Finish.Delegate && (!canDelegate || agent.state.value.busy)) {
            return notifyUser("Agent unavailable.")
        }
        session?.stop(action)
        update()
    }

    fun cancel() {
        session?.job?.cancel()
    }

    private fun start() {
        scope.launch(start = CoroutineStart.UNDISPATCHED) {
            val active = Session(coroutineContext.job)
            session = active
            update()
            try {
                val field = editor.capture() ?: return@launch notifyUser("Select a non-private text field first.")
                val audio = foreground.record(
                    active.finish,
                    onReady = {
                        active.ready = true
                        update()
                    },
                    onLevel = { active.level = it }
                )
                update()
                ensureActive()
                if (active.action == Finish.Delegate) {
                    if (!agent.delegate(audio)) return@launch notifyUser("Agent unavailable.")
                    val intent = Intent(service, MainActivity::class.java)
                        .setAction("agent.VOICE")
                        .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)
                    runCatching { service.startActivity(intent) }
                        .onFailure { notifyUser("Open Agent for task progress.") }
                    return@launch
                }
                val result = api.transcribe(audio, active.action == Finish.Shorten)
                ensureActive()
                if (!field.insert(result)) notifyUser("Text field changed. Dictation wasn’t inserted.")
            } catch (error: CancellationException) {
                throw error
            } catch (error: Exception) {
                ensureActive()
                notifyUser(error.userMessage())
            } finally {
                session = null
                update()
            }
        }
    }

    private fun Exception.userMessage(): String = when (this) {
        is SignInError -> reason
        is DictationError -> reason
        is HttpError -> when (status) {
            401 -> "Sign in again in Agent."
            403, 404 -> "Check ChatGPT plan access for audio."
            429 -> "ChatGPT usage limit reached. Try again later."
            else -> "ChatGPT couldn’t transcribe this recording."
        }
        else -> "Dictation failed. Check your connection and try again."
    }

    private fun notifyUser(message: String) = Toast.makeText(service, message, Toast.LENGTH_SHORT).show()
}
