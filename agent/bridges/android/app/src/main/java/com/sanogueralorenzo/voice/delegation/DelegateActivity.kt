package com.sanogueralorenzo.voice.delegation

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Canvas
import android.os.Bundle
import android.view.View
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.lifecycleScope
import com.sanogueralorenzo.voice.MainActivity
import com.sanogueralorenzo.voice.VoiceApp
import com.sanogueralorenzo.voice.dictation.DictationError
import com.sanogueralorenzo.voice.dictation.VoiceIcon
import com.sanogueralorenzo.voice.dictation.VoiceIndicator
import com.sanogueralorenzo.voice.dictation.record
import com.sanogueralorenzo.voice.ui.theme.VoiceTheme
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class DelegateActivity : VoiceTaskActivity(reply = false)
class ReplyActivity : VoiceTaskActivity(reply = true)

abstract class VoiceTaskActivity(private val reply: Boolean) : ComponentActivity() {
    private var chatTitle by mutableStateOf<String?>(null)
    private val stop = CompletableDeferred<Unit>()
    private var capture: Job? = null
    private var requesting = false
    private var ready by mutableStateOf(false)
    @Volatile private var level = 0f
    private var sending by mutableStateOf(false)
    private val microphone = registerForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        requesting = false
        if (!granted) open("agent.SETTINGS", "Allow microphone access to record.")
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if ((!reply && intent.action != Intent.ACTION_ASSIST) || savedInstanceState != null) {
            finish()
            return
        }
        enableEdgeToEdge()
        setContent {
            VoiceTheme {
                Box(Modifier.fillMaxSize().navigationBarsPadding().padding(20.dp), contentAlignment = Alignment.BottomCenter) {
                    Surface(shape = MaterialTheme.shapes.extraLarge, tonalElevation = 4.dp) {
                        Column(
                            Modifier.widthIn(min = 280.dp).padding(24.dp),
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.spacedBy(16.dp)
                        ) {
                            Box(Modifier.size(56.dp), contentAlignment = Alignment.Center) {
                                val icon = when {
                                    sending -> VoiceIcon.Task
                                    ready -> VoiceIcon.Listening
                                    else -> VoiceIcon.Preparing
                                }
                                AndroidView(
                                    factory = { TaskIndicator(it) { level } },
                                    modifier = Modifier.size(36.dp),
                                    onRelease = { it.indicator.stop() },
                                    update = { it.indicator.show(icon, resources.configuration.isNightModeActive) }
                                )
                            }
                            Text(when {
                                sending -> "Sending…"
                                ready -> "Listening…"
                                else -> "Preparing…"
                            }, style = MaterialTheme.typography.headlineSmall)
                            chatTitle?.let {
                                Text("Reply to $it", maxLines = 2, overflow = TextOverflow.Ellipsis)
                            }
                            Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                                TextButton(enabled = !sending, onClick = { finish() }) { Text("Cancel") }
                                Button(enabled = ready && !sending, onClick = {
                                    sending = true
                                    if (!stop.complete(Unit)) sending = false
                                }) {
                                    Text(if (reply) "Send reply" else "Send task")
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    override fun onResume() {
        super.onResume()
        if (isFinishing || requesting || capture != null) return
        capture = lifecycleScope.launch {
            val graph = (application as VoiceApp).appGraph
            val agent = graph.agentLink
            val state = agent.state.first { !it.busy || it.address != null }
            val host = agent.host ?: return@launch open("agent.SESSION", "Pair a computer in Sessions.")
            if (state.busy) return@launch open("agent.SESSION", "A task is already being sent.")
            try {
                graph.account.restore()
                if (graph.account.state.value.active == null) {
                    return@launch open("agent.SETTINGS", "Sign in to use voice.")
                }
                if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                    requesting = true
                    microphone.launch(Manifest.permission.RECORD_AUDIO)
                    return@launch
                }
                val chat = if (reply) withContext(Dispatchers.IO) { host.selected() } else null
                chatTitle = chat?.title
                val audio = record(this@VoiceTaskActivity, stop, { ready = true }, { level = it })
                if (sending && agent.send(host, chat?.session) { graph.voiceApi.transcribe(audio, shorten = false) }) {
                    open("agent.SESSION")
                } else {
                    audio.fill(0)
                    open("agent.SESSION", "Recording ended without sending.")
                }
            } catch (error: CancellationException) {
                throw error
            } catch (error: Exception) {
                val reason = when {
                    error is DictationError -> error.reason
                    reply && chatTitle == null -> "Check the connection and select a chat in Sessions."
                    else -> "Couldn’t record. Try again."
                }
                open("agent.SESSION", reason)
            }
        }
    }

    override fun onPause() {
        super.onPause()
        capture?.cancel()
        capture = null
        if (!requesting && !isFinishing) finish()
    }

    private fun open(action: String, message: String? = null) {
        message?.let { Toast.makeText(this, it, Toast.LENGTH_SHORT).show() }
        startActivity(Intent(this, MainActivity::class.java).setAction(action)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP))
        finish()
    }
}

private class TaskIndicator(context: Context, level: () -> Float) : View(context) {
    val indicator = VoiceIndicator(level) { invalidate() }

    override fun onDraw(canvas: Canvas) {
        indicator.draw(canvas, width.toFloat())
    }
}
