package com.sanogueralorenzo.voice.home

import android.Manifest
import android.content.Intent
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.TouchApp
import androidx.compose.material.icons.rounded.Tune
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import com.airbnb.mvrx.compose.collectAsStateWithLifecycle
import com.airbnb.mvrx.compose.mavericksViewModel
import com.sanogueralorenzo.voice.R

@Composable
fun VoiceHomeScreen(onOpenMicPosition: () -> Unit) {
    val model = mavericksViewModel<VoiceHomeViewModel, VoiceHomeState>()
    val state by model.collectAsStateWithLifecycle()
    val context = LocalContext.current
    var denied by rememberSaveable { mutableStateOf(false) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        denied = !granted
        model.refresh()
    }
    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { model.refresh() }
    val colors = MaterialTheme.colorScheme
    val typography = MaterialTheme.typography
    Column(
        Modifier.fillMaxSize().safeDrawingPadding().verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp, vertical = 36.dp),
        verticalArrangement = Arrangement.spacedBy(22.dp)
    ) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            Icon(painterResource(R.drawable.ic_logo), null, Modifier.size(68.dp), tint = Color.Unspecified)
            Text("Voice", style = typography.headlineLarge, fontWeight = FontWeight.SemiBold)
        }
        Text("Dictate from your keyboard", style = typography.headlineSmall, fontWeight = FontWeight.Medium)
        Surface(shape = RoundedCornerShape(24.dp), color = colors.surfaceContainer) {
            Column(Modifier.padding(20.dp), verticalArrangement = Arrangement.spacedBy(20.dp)) {
                Gesture("Start", "Tap the mic and speak.")
                Gesture("Finish", "Tap again to insert text.")
                Gesture("Shorten", "Hold to shorten it.")
            }
        }
        Text(
            "ChatGPT sign-in currently blocks audio transcription. To use your keyboard’s mic, turn off Voice in Accessibility.",
            style = typography.bodyMedium, color = colors.error
        )
        state.email?.let { email ->
            Column {
                SetupAction(Icons.Rounded.Mic, "Microphone", state.microphone, if (denied) "Settings" else "Allow") {
                    if (denied) {
                        context.startActivity(
                            Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:${context.packageName}".toUri())
                        )
                    } else {
                        permission.launch(Manifest.permission.RECORD_AUDIO)
                    }
                }
                SetupAction(Icons.Rounded.TouchApp, "Accessibility", state.accessibility, "Enable") {
                    context.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS))
                }
                Text(
                    "Voice places an invisible button over your keyboard’s mic and uses Accessibility to insert text into the field you’re editing.",
                    style = typography.bodyMedium, color = colors.onSurfaceVariant
                )
                SetupAction(Icons.Rounded.Tune, "Mic position", false, "Adjust", onOpenMicPosition)
            }
            Column {
                Text(email, style = typography.bodyMedium)
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                    TextButton(onClick = {
                        context.startActivity(Intent(Intent.ACTION_VIEW, "https://chatgpt.com/settings/usage".toUri()))
                    }) { Text("Manage usage") }
                    TextButton(onClick = model::signOut) { Text("Sign out") }
                }
            }
        } ?: Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
            Text(
                "Voice sends recordings to OpenAI for transcription. Shorten sends the transcript in a separate request.",
                style = typography.bodyMedium, color = colors.onSurfaceVariant
            )
            if (state.connecting) {
                Text("Finish signing in using your browser.")
                TextButton(onClick = model::cancelSignIn) { Text("Cancel") }
            } else if (state.savedAccounts.isNotEmpty()) {
                Column {
                    Text("Choose a ChatGPT account", fontWeight = FontWeight.Medium)
                    state.savedAccounts.forEachIndexed { index, label ->
                        TextButton(onClick = { model.signIn(index) }) { Text(label) }
                    }
                    TextButton(onClick = { model.signIn() }) { Text("Use another account") }
                }
            } else {
                Button(onClick = { model.signIn() }, modifier = Modifier.fillMaxWidth()) {
                    Text("Continue with ChatGPT", modifier = Modifier.padding(vertical = 6.dp))
                }
            }
        }
        state.message?.let { Text(it, color = colors.error, style = typography.bodyMedium) }
    }
}

@Composable
private fun Gesture(title: String, detail: String) {
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(title, Modifier.weight(1f), fontWeight = FontWeight.SemiBold)
        Text(detail, Modifier.weight(2.6f), color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

@Composable
private fun SetupAction(icon: ImageVector, name: String, enabled: Boolean, label: String, action: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().padding(vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Icon(icon, null)
        Text(name, Modifier.weight(1f))
        if (enabled) {
            Icon(Icons.Rounded.CheckCircle, "Enabled", tint = MaterialTheme.colorScheme.primary)
        } else {
            TextButton(onClick = action) { Text(label) }
        }
    }
}
