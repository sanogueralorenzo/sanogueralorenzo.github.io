package com.sanogueralorenzo.voice.overlay

import android.accessibilityservice.AccessibilityService
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.res.Configuration
import android.view.accessibility.AccessibilityEvent
import android.widget.Toast
import com.sanogueralorenzo.voice.VoiceApp
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class OverlayAccessibilityService : AccessibilityService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val graph by lazy { (application as VoiceApp).appGraph }
    private val repository by lazy { graph.overlayRepository }
    private val updates = Channel<Unit>(Channel.CONFLATED)
    private var hideJob: Job? = null
    private val dictation by lazy {
        OverlayDictation(this, graph.voiceApi, graph.agentLink, repository, scope, ::update)
    }
    private val overlay by lazy { KeyboardOverlay(this, dictation) }

    private val screenOff = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = dictation.cancel()
    }

    override fun onCreate() {
        super.onCreate()
        registerReceiver(screenOff, IntentFilter(Intent.ACTION_SCREEN_OFF), RECEIVER_NOT_EXPORTED)
    }

    override fun onServiceConnected() {
        scope.launch {
            try {
                graph.account.restore()
            } catch (error: CancellationException) {
                throw error
            } catch (_: Exception) {
                Toast.makeText(this@OverlayAccessibilityService, "Open Voice to check your saved account.", Toast.LENGTH_SHORT).show()
            }
            combine(repository.livePositions, graph.account.state) { value, account ->
                value.takeIf { account.active != null }
            }.distinctUntilChanged().collectLatest { positions ->
                if (positions == null) {
                    disableOverlay()
                } else {
                    update()
                    for (event in updates) render(positions)
                }
            }
        }
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        update()
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) = update()
    override fun onInterrupt() = dictation.cancel()

    override fun onDestroy() {
        unregisterReceiver(screenOff)
        scope.cancel()
        dictation.cancel()
        overlay.release()
        super.onDestroy()
    }

    private fun update() {
        updates.trySend(Unit)
    }

    private fun disableOverlay() {
        hideJob?.cancel()
        hideJob = null
        overlay.hide()
        dictation.cancel()
    }

    private suspend fun render(positions: OverlayPositions) {
        val state = dictation.state
        val (permitted, keyboard) = withContext(Dispatchers.IO) {
            val allowed = repository.hasRecordAudioPermission()
            allowed to if (allowed) keyboard(state != DictationState.Idle) else null
        }
        if (!permitted) return disableOverlay()
        if (dictation.state != state) return
        if (keyboard != null) {
            hideJob?.cancel()
            hideJob = null
            overlay.show(keyboard, positions, state)
            return
        }
        overlay.hide()
        if (dictation.capturing && hideJob == null) {
            hideJob = scope.launch {
                delay(200)
                val hidden = withContext(Dispatchers.IO) { keyboardWindow() == null }
                hideJob = null
                if (hidden && dictation.capturing) dictation.cancel()
            }
        }
    }
}
