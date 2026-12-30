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
import androidx.compose.ui.platform.LocalUriHandler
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
internal fun AgentCard(ready: Boolean) {
    val graph = (LocalContext.current.applicationContext as VoiceApp).appGraph
    val agent = graph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    Column(Modifier.fillMaxWidth().padding(18.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        if (state.address == null) {
            PairAgent(agent, state.busy)
            state.message?.let { Text(it) }
            return@Column
        }
        Text(state.route ?: state.address.orEmpty(), style = MaterialTheme.typography.titleMedium)
        state.message?.let { SelectionContainer { Text(it) } }
        state.url?.takeIf { it.startsWith("codex://threads/") || it.startsWith("claude://resume?session=") }?.let { url ->
            val handler = LocalUriHandler.current
            var showLink by remember(url) { mutableStateOf(false) }
            if (showLink) SelectionContainer { Text(url) }
            else TextButton(onClick = {
                if (runCatching { handler.openUri(url) }.isFailure) showLink = true
            }) { Text("Open session") }
        }
        if (state.busy) {
            state.approval?.let { SelectionContainer { Text(it) } }
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                state.decision?.let { id ->
                    Button(onClick = { agent.decide(id, true) }) { Text("Allow once") }
                    TextButton(onClick = { agent.decide(id, false) }) { Text("Deny") }
                }
                TextButton(onClick = agent::stop) { Text("Stop") }
            }
        } else {
            if (ready) {
                val overlay = graph.overlayRepository
                val swipe by overlay.swipeToDelegate.collectAsStateWithLifecycle()
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("Swipe up on the keyboard mic to delegate", Modifier.weight(1f))
                    Switch(checked = swipe, onCheckedChange = overlay::setSwipeToDelegate)
                }
            } else Text("Sign in and allow microphone access to record a task.")
            RecordTask(agent, ready) {
                graph.overlayRepository.setSwipeToDelegate(false)
                agent.forget()
            }
        }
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
            permission.launch(Manifest.permission.ACCESS_LOCAL_NETWORK)
        }) { Text("Pair") }
        TextButton(enabled = !busy, onClick = { expanded = false; code.clearText() }) { Text("Cancel") }
    }
}

@Composable
private fun RecordTask(agent: AgentLink, ready: Boolean, forget: () -> Unit) {
    val context = LocalContext.current
    var capture by remember { mutableStateOf<CompletableDeferred<Unit>?>(null) }
    var recording by remember { mutableStateOf(false) }
    var submit by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    LifecycleEventEffect(Lifecycle.Event.ON_STOP) { capture = null }
    val finish = capture
    LaunchedEffect(finish) {
        if (finish == null) return@LaunchedEffect
        try {
            val audio = record(context, finish, { recording = true }, {})
            ensureActive()
            if (submit && capture === finish) agent.delegate(audio)
            else error = "Recording expired."
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            error = "Couldn’t record. Check microphone access and try again."
        } finally {
            if (capture === finish) capture = null
        }
    }
    error?.let { Text(it, color = MaterialTheme.colorScheme.error) }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        if (finish == null) {
            Button(enabled = ready, onClick = {
                error = null
                recording = false
                submit = false
                capture = CompletableDeferred()
            }) { Text("Record task") }
            TextButton(onClick = forget) { Text("Forget host") }
        } else {
            Button(enabled = recording && !submit, onClick = {
                submit = finish.complete(Unit)
            }) { Text(if (recording) "Delegate" else "Starting…") }
            TextButton(onClick = { capture = null }) { Text("Cancel") }
        }
    }
}
