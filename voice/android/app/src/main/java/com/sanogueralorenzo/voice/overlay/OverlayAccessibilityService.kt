package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.AccessibilityServiceInfo
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.Build
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityWindowInfo
import android.widget.Toast
import androidx.core.content.ContextCompat
import com.sanogueralorenzo.voice.VoiceApp
import com.sanogueralorenzo.voice.account.SignInError
import com.sanogueralorenzo.voice.dictation.DictationError
import com.sanogueralorenzo.voice.dictation.Recording
import com.sanogueralorenzo.voice.network.HttpError
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

internal enum class MicState { IDLE, RECORDING, PROCESSING }

class OverlayAccessibilityService : AccessibilityService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val graph by lazy { (application as VoiceApp).appGraph }
    private val repository by lazy { graph.overlayRepository }
    private val editor = AccessibilityEditor(this)
    private val foreground = OverlayRecordingForeground(this)
    private var recording: Recording? = null
    private var target: AccessibilityEditor.Target? = null
    private var processing: Job? = null
    private var hideJob: Job? = null
    private val window by lazy {
        OverlayWindowController(this, repository, onTap = {
            when {
                processing != null -> cancel()
                recording != null -> finish(shorten = false)
                else -> start()
            }
        }, onLongPress = {
            if (recording != null) finish(shorten = true)
            true
        })
    }
    private val screenOff = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = cancel()
    }

    override fun onServiceConnected() {
        runningService = this
        if (Build.VERSION.SDK_INT >= 33) {
            serviceInfo = serviceInfo.apply {
                flags = flags or AccessibilityServiceInfo.FLAG_INPUT_METHOD_EDITOR
            }
        }
        ContextCompat.registerReceiver(this, screenOff, IntentFilter(Intent.ACTION_SCREEN_OFF), ContextCompat.RECEIVER_NOT_EXPORTED)
        window.observeSettings(scope)
        scope.launch {
            repository.readConfig()
            try {
                graph.account.restore()
            } catch (_: Exception) {
                notifyUser("Open Voice to check your saved account.")
            }
            graph.account.state.collect { account ->
                if (account.active == null) cancel()
                update()
            }
        }
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) = update()
    override fun onInterrupt() = cancel()

    override fun onDestroy() {
        if (runningService === this) runningService = null
        runCatching { unregisterReceiver(screenOff) }
        scope.cancel()
        cancel()
        window.hide()
        super.onDestroy()
    }

    private fun keyboardVisible() = windows.any { it.type == AccessibilityWindowInfo.TYPE_INPUT_METHOD }

    private fun update() {
        if (!scope.isActive) return
        if (positioningActive || graph.account.state.value.active == null || !repository.hasRecordAudioPermission()) {
            window.hide()
            return
        }
        if (!keyboardVisible()) {
            window.hide()
            if (recording != null && hideJob == null) {
                hideJob = scope.launch {
                    delay(200)
                    if (!keyboardVisible()) cancel()
                }
            }
            return
        }
        hideJob?.cancel()
        hideJob = null
        window.show(repository.currentConfig(), when {
            recording != null -> MicState.RECORDING
            processing != null -> MicState.PROCESSING
            else -> MicState.IDLE
        })
    }

    private fun start() {
        val field = editor.capture() ?: return notifyUser("Select a non-private text field first.")
        try {
            foreground.start()
            target = field
            recording = Recording.start(this, onFailure = {
                cancel()
                notifyUser("Recording interrupted.")
            }, onLimit = { finish(shorten = false) })
            update()
        } catch (_: Exception) {
            cancel()
            notifyUser("Couldn’t start recording. Check microphone access.")
        }
    }

    private fun finish(shorten: Boolean) {
        val mic = recording ?: return
        val field = target ?: return
        recording = null
        target = null
        processing = scope.launch(start = CoroutineStart.UNDISPATCHED) {
            try {
                val audio = try {
                    withContext(NonCancellable + Dispatchers.IO) { mic.finish() }
                } finally {
                    foreground.stop()
                }
                ensureActive()
                val result = graph.voiceApi.transcribe(audio, shorten)
                ensureActive()
                if (!field.insert(result)) notifyUser("Text field changed. Dictation wasn’t inserted.")
            } catch (error: CancellationException) {
                throw error
            } catch (error: Exception) {
                notifyUser(when (error) {
                    is SignInError -> error.reason
                    is DictationError -> error.reason
                    is HttpError -> when (error.status) {
                        401 -> "Sign in again in Voice."
                        403, 404 -> "Check ChatGPT plan access for audio."
                        429 -> "ChatGPT usage limit reached. Try again later."
                        else -> "ChatGPT couldn’t transcribe this recording."
                    }
                    else -> "Dictation failed. Check your connection and try again."
                })
            } finally {
                processing = null
                update()
            }
        }
        update()
    }

    private fun cancel() {
        hideJob?.cancel()
        hideJob = null
        processing?.cancel()
        recording?.close()
        recording = null
        target = null
        foreground.stop()
        update()
    }

    private fun notifyUser(message: String) = Toast.makeText(this, message, Toast.LENGTH_SHORT).show()

    companion object {
        private var runningService: OverlayAccessibilityService? = null
        private var positioningActive = false

        fun setPositioningActive(active: Boolean) {
            positioningActive = active
            runningService?.update()
        }
    }
}
