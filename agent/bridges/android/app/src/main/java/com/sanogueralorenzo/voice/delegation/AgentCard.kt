package com.sanogueralorenzo.voice.delegation

import android.Manifest
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.text.input.clearText
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedSecureTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.sanogueralorenzo.voice.VoiceApp

@Composable
internal fun AgentCard() {
    val graph = (LocalContext.current.applicationContext as VoiceApp).appGraph
    val agent = graph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    Column(Modifier.fillMaxWidth().padding(18.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        if (state.address == null) {
            Text("Connect a computer", Modifier.padding(end = 48.dp), style = MaterialTheme.typography.titleLarge)
            PairAgent(agent, state.busy)
            state.message?.let { Text(it) }
            return@Column
        }
        Text(state.address.orEmpty(), style = MaterialTheme.typography.titleMedium)
        TextButton(enabled = !state.busy, onClick = agent::forget) { Text("Forget computer") }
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
