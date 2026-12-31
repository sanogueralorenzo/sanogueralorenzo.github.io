package com.sanogueralorenzo.voice.delegation

import android.Manifest
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.text.input.clearText
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedSecureTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.sanogueralorenzo.voice.VoiceApp
import com.sanogueralorenzo.voice.dictation.record
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.ensureActive

@Composable
internal fun AgentCard() {
    val graph = (LocalContext.current.applicationContext as VoiceApp).appGraph
    val agent = graph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    Column(Modifier.fillMaxWidth().padding(18.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        if (state.address == null) {
            Text("Connect a computer", style = MaterialTheme.typography.titleLarge)
            Text("Pair to browse sessions and delegate tasks. Dictation and shortening work independently.")
            PairAgent(agent, state.busy)
            state.message?.let { Text(it) }
            return@Column
        }
        Text(state.address.orEmpty(), style = MaterialTheme.typography.titleMedium)
        val overlay = graph.overlayRepository
        val swipe by overlay.swipeToDelegate.collectAsStateWithLifecycle()
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Swipe up on the keyboard mic to delegate", Modifier.weight(1f))
            Switch(checked = swipe, onCheckedChange = overlay::setSwipeToDelegate)
        }
        val alerts by agent.alerts.enabled.collectAsStateWithLifecycle()
        val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
            agent.alerts.enable(it)
        }
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Notify when a task finishes or needs approval while connected", Modifier.weight(1f))
            Switch(checked = alerts, onCheckedChange = {
                if (it) permission.launch(Manifest.permission.POST_NOTIFICATIONS) else agent.alerts.enable(false)
            })
        }
        TextButton(enabled = !state.busy, onClick = {
            overlay.setSwipeToDelegate(false)
            agent.forget()
        }) { Text("Forget computer") }
    }
}

@Composable
private fun PairAgent(agent: AgentLink, busy: Boolean) {
    var expanded by remember { mutableStateOf(false) }
    val code = remember { TextFieldState() }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        if (it && code.text.isNotBlank()) agent.pair(code.text.toString().trim())
    }
    if (!expanded) {
        TextButton(enabled = !busy, onClick = { expanded = true }) { Text("Pair Agent") }
        return
    }
    Text("Paste the private code from agent-run pair and start agent-run serve on your computer.")
    OutlinedSecureTextField(state = code, enabled = !busy, label = { Text("Pairing code") })
    FlowRow {
        Button(enabled = !busy && code.text.isNotBlank(), onClick = {
            val text = code.text.toString().trim()
            val address = text.substringBefore(':')
            val octet = address.substringAfter('.').substringBefore('.').toIntOrNull() ?: -1
            if (address.startsWith("100.") && octet in 64..127) agent.pair(text)
            else permission.launch(Manifest.permission.ACCESS_LOCAL_NETWORK)
        }) { Text("Pair") }
        TextButton(enabled = !busy, onClick = { expanded = false; code.clearText() }) { Text("Cancel") }
    }
}

private enum class Finish { Dictate, Shorten, Delegate }

@Composable
internal fun Recorder(ready: Boolean, assistant: Boolean, consumed: () -> Unit) {
    val context = LocalContext.current
    val graph = (context.applicationContext as VoiceApp).appGraph
    val agent = graph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    var capture by remember { mutableStateOf<CompletableDeferred<Unit>?>(null) }
    var recording by remember { mutableStateOf(false) }
    var result by remember { mutableStateOf<String?>(null) }
    var action by remember { mutableStateOf<Finish?>(null) }
    fun start() {
        action = null
        recording = false
        result = null
        capture = CompletableDeferred()
    }
    LifecycleEventEffect(Lifecycle.Event.ON_STOP) {
        capture = null
        result = null
    }
    val finish = capture
    LaunchedEffect(finish) {
        if (finish == null) return@LaunchedEffect
        try {
            val audio = record(context, finish, { recording = true }, {})
            ensureActive()
            when (action) {
                Finish.Delegate -> if (!agent.delegate(audio)) result = "Agent unavailable."
                Finish.Dictate, Finish.Shorten -> result = graph.voiceApi.transcribe(audio, action == Finish.Shorten)
                null -> result = "Recording expired."
            }
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            result = "Couldn’t transcribe. Check microphone access, sign-in and connection."
        } finally {
            if (capture === finish) capture = null
            consumed()
        }
    }
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        if (assistant && finish == null) {
            Text("Assistant", style = MaterialTheme.typography.titleLarge)
            Text(if (state.address == null) "Pair in Sessions to delegate. You can still dictate here."
                 else "Record a task, then tap Delegate to send it to a new session.")
        }
        if (ready && finish == null) {
            Button(enabled = !state.busy, onClick = ::start, modifier = Modifier.fillMaxWidth()) {
                Text(if (assistant && state.address != null) "Record task" else "Record")
            }
        } else if (finish != null) {
            Text(if (action != null) "Transcribing…" else if (recording) "Listening…" else "Starting…")
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Finish.entries.filter { it != Finish.Delegate || state.address != null }.forEach { mode ->
                    Button(enabled = recording && action == null, onClick = {
                        action = mode
                        finish.complete(Unit)
                    }) { Text(mode.name) }
                }
                TextButton(onClick = { capture = null }) { Text("Cancel") }
            }
        }
        state.message?.let { Text(it) }
        result?.let {
            SelectionContainer { Text(it) }
            TextButton(onClick = { result = null }) { Text("Dismiss") }
        }
    }
}
