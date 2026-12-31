package com.sanogueralorenzo.voice.home

import android.Manifest
import android.content.Intent
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.automirrored.rounded.OpenInNew
import androidx.compose.material.icons.rounded.AccessibilityNew
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.Person
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material3.Button
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import com.airbnb.mvrx.compose.collectAsStateWithLifecycle
import com.airbnb.mvrx.compose.mavericksViewModel
import com.sanogueralorenzo.voice.R
import com.sanogueralorenzo.voice.delegation.AgentCard
import com.sanogueralorenzo.voice.delegation.Recorder
import com.sanogueralorenzo.voice.VoiceApp
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Switch
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import java.text.DateFormat
import java.util.Date
import com.sanogueralorenzo.voice.overlay.DictationBadge
import com.sanogueralorenzo.voice.overlay.DictationState

@Composable
fun VoiceHomeScreen(settings: Boolean, assistant: Boolean, consumed: () -> Unit, onOpenMicPosition: () -> Unit) {
    val model = mavericksViewModel<VoiceHomeViewModel, VoiceHomeState>()
    val state by model.collectAsStateWithLifecycle()
    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { model.refresh() }

    Column(
        Modifier.fillMaxSize().verticalScroll(rememberScrollState()),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Column(
            Modifier.widthIn(max = 560.dp).fillMaxWidth().padding(horizontal = 20.dp, vertical = 24.dp),
            verticalArrangement = Arrangement.spacedBy(24.dp)
        ) {
            val history = (LocalContext.current.applicationContext as VoiceApp).appGraph.history
            val entries by history.entries.collectAsStateWithLifecycle()
            val email = state.email
            if (settings) Text("Settings", style = MaterialTheme.typography.headlineLarge)
            else VoiceHeader(state)
            state.message?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            if (email == null) SignIn(state, model::signIn, model::cancelSignIn)
            if (settings) {
                if (email != null) {
                    AccountSettings(email, model::signOut)
                    KeyboardSettings(state, model::refresh, onOpenMicPosition)
                }
                Section("Transcription history") {
                    Column(Modifier.padding(18.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("Save text on this phone", Modifier.weight(1f))
                            Switch(checked = entries != null, onCheckedChange = history::enable)
                        }
                        Text("Keep up to 50 encrypted transcripts. Turning this off deletes them. No audio is saved.")
                        if (!entries.isNullOrEmpty()) TextButton(onClick = { history.enable(true) }) { Text("Clear history") }
                    }
                }
                Section("Sessions") { AgentCard() }
            } else {
                if (email != null && (!state.microphone || !state.accessibility)) KeyboardSettings(state, model::refresh, onOpenMicPosition)
                Recorder(email != null && state.microphone, assistant, consumed)
                Section("Keyboard dictation") {
                    Column(Modifier.padding(18.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
                        Gesture(DictationState.Recording, "Tap the mic. Speak when five dots appear.")
                        Gesture(DictationState.Transcribing, "Tap again to insert the transcript.")
                        Gesture(DictationState.Shortening, "Hold instead to shorten it first.")
                    }
                }
                entries?.let { items ->
                    Section("Transcriptions") {
                        Column(Modifier.padding(18.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                            if (items.isEmpty()) Text("Your next transcript will appear here.")
                            items.forEach {
                                Text(DateFormat.getDateTimeInstance().format(Date(it.time)), style = MaterialTheme.typography.labelMedium)
                                SelectionContainer { Text(it.text) }
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun VoiceHeader(state: VoiceHomeState) {
    val subtitle = when {
        state.email == null -> "Dictate from your keyboard"
        state.microphone && state.accessibility -> "Ready to dictate"
        else -> "Finish setup to start dictating"
    }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Icon(painterResource(R.drawable.ic_logo), null, Modifier.size(60.dp), tint = Color.Unspecified)
        Column {
            Text("Voice", style = MaterialTheme.typography.headlineLarge, fontWeight = FontWeight.SemiBold)
            Text(subtitle, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

@Composable
private fun Section(title: String, content: @Composable () -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Text(
            title, Modifier.padding(start = 4.dp).semantics { heading() },
            style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold
        )
        Surface(
            Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(22.dp),
            color = MaterialTheme.colorScheme.surfaceContainer
        ) {
            content()
        }
    }
}

@Composable
private fun KeyboardSettings(state: VoiceHomeState, refresh: () -> Unit, onOpenMicPosition: () -> Unit) {
    val context = LocalContext.current
    var denied by rememberSaveable { mutableStateOf(false) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        denied = !granted
        refresh()
    }
    Section("Keyboard") {
        Column {
            AccessRow(Icons.Rounded.Mic, "Microphone", state.microphone, if (denied) "Settings" else "Allow") {
                if (denied) {
                    context.startActivity(
                        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:${context.packageName}".toUri())
                    )
                } else {
                    permission.launch(Manifest.permission.RECORD_AUDIO)
                }
            }
            AccessRow(Icons.Rounded.AccessibilityNew, "Accessibility", state.accessibility, "Enable") {
                context.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS))
            }
            if (!state.accessibility) {
                Text(
                    "Agent uses Accessibility to place the mic control on your keyboard and insert dictated text.",
                    Modifier.padding(start = 18.dp, end = 18.dp, bottom = 16.dp),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
            HorizontalDivider(Modifier.padding(horizontal = 18.dp), color = MaterialTheme.colorScheme.outlineVariant)
            Row(
                Modifier.fillMaxWidth().clickable(role = Role.Button, onClick = onOpenMicPosition).padding(18.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Icon(Icons.Rounded.Tune, null, tint = MaterialTheme.colorScheme.primary)
                Column(Modifier.weight(1f)) {
                    Text("Mic position", fontWeight = FontWeight.Medium)
                    Text(
                        "Adjust size and placement",
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
                Icon(Icons.AutoMirrored.Rounded.KeyboardArrowRight, null)
            }
        }
    }
}

@Composable
private fun AccessRow(icon: ImageVector, name: String, enabled: Boolean, label: String, action: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    val interaction = if (enabled) {
        Modifier.semantics(mergeDescendants = true) {}
    } else {
        Modifier.clickable(role = Role.Button, onClick = action)
    }
    Row(
        Modifier.fillMaxWidth().then(interaction).padding(horizontal = 18.dp, vertical = 16.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        Icon(icon, null, tint = colors.primary)
        FlowRow(
            Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            itemVerticalAlignment = Alignment.CenterVertically
        ) {
            Text(name, Modifier.padding(end = 8.dp), fontWeight = FontWeight.Medium)
            if (enabled) {
                Icon(Icons.Rounded.CheckCircle, "Enabled", tint = colors.primary)
            } else {
                Text(label, color = colors.primary, style = MaterialTheme.typography.labelLarge)
            }
        }
    }
}

@Composable
private fun Gesture(state: DictationState, instruction: String) {
    val dark = isSystemInDarkTheme()
    val badge = remember(dark) { DictationBadge(dark) }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
        Canvas(Modifier.size(30.dp)) { badge.draw(drawContext.canvas.nativeCanvas, state, size.minDimension) }
        Text(instruction, style = MaterialTheme.typography.bodyMedium)
    }
}

@Composable
private fun AccountSettings(email: String, signOut: () -> Unit) {
    val context = LocalContext.current
    Section("ChatGPT account") {
        Column(Modifier.padding(horizontal = 8.dp, vertical = 6.dp)) {
            Row(
                Modifier.padding(10.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(14.dp)
            ) {
                Icon(Icons.Rounded.Person, null, tint = MaterialTheme.colorScheme.primary)
                Text(email)
            }
            FlowRow(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                TextButton(onClick = {
                    context.startActivity(Intent(Intent.ACTION_VIEW, "https://chatgpt.com/settings/usage".toUri()))
                }) {
                    Text("Manage usage")
                    Icon(Icons.AutoMirrored.Rounded.OpenInNew, null, Modifier.padding(start = 6.dp).size(16.dp))
                }
                TextButton(onClick = signOut) { Text("Sign out", color = MaterialTheme.colorScheme.error) }
            }
        }
    }
}

@Composable
private fun SignIn(state: VoiceHomeState, signIn: (Int?) -> Unit, cancel: () -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
        Text(
            "Sign in through Codex on this phone. Voice sends recordings to OpenAI for transcription. Shorten sends the transcript separately.",
            style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant
        )
        when {
            state.connecting -> {
                Text("Finish signing in using your browser.")
                TextButton(onClick = cancel) { Text("Cancel") }
            }
            state.savedAccounts.isNotEmpty() -> {
                Column {
                    Text("Choose a ChatGPT account", fontWeight = FontWeight.Medium)
                    state.savedAccounts.forEachIndexed { index, label ->
                        TextButton(onClick = { signIn(index) }) { Text(label) }
                    }
                    TextButton(onClick = { signIn(null) }) { Text("Use another account") }
                }
            }
            else -> Button(onClick = { signIn(null) }, modifier = Modifier.fillMaxWidth()) {
                Text("Continue with ChatGPT", modifier = Modifier.padding(vertical = 6.dp))
            }
        }
    }
}
