package remote

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.LifecycleStartEffect

@Composable
fun App(remote: Remote) = Theme {
    LifecycleStartEffect(remote) {
        remote.visibility(true)
        onStopOrDispose { remote.visibility(false) }
    }
    Surface(Modifier.fillMaxSize(), color = colors.surface) {
        Column(Modifier.safeDrawingPadding().imePadding()) {
            if (remote.notice.isNotEmpty()) {
                Row(Modifier.fillMaxWidth().background(colors.errorContainer).padding(start = 16.dp),
                    verticalAlignment = Alignment.CenterVertically) {
                    Text(remote.notice, Modifier.weight(1f), color = colors.onErrorContainer, fontSize = 14.sp)
                    Action(Symbol.Close) { remote.notice = "" }
                }
            }
            if (remote.screen == Screen.Pair) Pairing(remote)
            else {
                val homeState = rememberSaveableStateHolder()
                if (!remote.connected && remote.screen != Screen.Settings) {
                    Text(if (remote.computer.isEmpty()) "Connecting…" else "Reconnecting…   Tap to retry",
                        Modifier.fillMaxWidth().background(colors.secondaryContainer)
                            .clickable { remote.refresh() }.padding(14.dp), fontSize = 13.sp)
                }
                BoxWithConstraints(Modifier.fillMaxSize()) {
                    remote.suggestion?.let { return@BoxWithConstraints Suggestion(remote, it) }
                    if (remote.screen == Screen.Settings) return@BoxWithConstraints Settings(remote)

                    val transcribing = remote.mic == Mic.Transcribing
                    val sending = remote.pending && remote.turn == null
                    val waiting = remote.waitingForReply
                    if (transcribing || sending || waiting) Loading(Modifier.align(Alignment.Center))
                    when {
                        transcribing -> Box(Modifier.align(Alignment.BottomCenter).padding(bottom = 20.dp)) {
                            Action(Symbol.Close, label = "Cancel transcription") { remote.cancelVoice() }
                        }
                        sending -> Unit
                        remote.screen == Screen.Home && remote.destination == null ->
                            homeState.SaveableStateProvider("home") { Home(remote) }
                        else -> Conversation(remote, maxWidth >= 780.dp, waiting)
                    }
                }
            }
        }
    }
}

@Composable
private fun Suggestion(remote: Remote, result: Result) {
    Column(Modifier.fillMaxSize().padding(horizontal = 22.dp, vertical = 18.dp),
        horizontalAlignment = Alignment.CenterHorizontally) {
        Column(Modifier.weight(1f).widthIn(max = 540.dp).fillMaxWidth().verticalScroll(rememberScrollState()),
            verticalArrangement = Arrangement.Center) {
            Brand(28)
            Spacer(Modifier.height(20.dp))
            Heading(if (result.choices.isEmpty()) "Right now" else "Which task?")
            Spacer(Modifier.height(20.dp))
            if (result.summary.isNotBlank()) Text(result.summary, lineHeight = 25.sp)
            result.choices.forEach { task ->
                Text(task.title, Modifier.fillMaxWidth().clickable(enabled = remote.canSubmit) { remote.send(choice = task.key) }
                    .padding(vertical = 18.dp), fontSize = 18.sp, lineHeight = 24.sp, maxLines = 3)
                HorizontalDivider(color = colors.outlineVariant)
            }
        }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Action(Symbol.Close) { remote.suggestion = null }
            if (result.choices.isNotEmpty() && !result.inspect) {
                Pill("Start fresh", enabled = remote.canSubmit) { remote.send(choice = "new") }
            }
        }
    }
}

@Composable
private fun Pairing(remote: Remote) {
    val link = remember { TextFieldState() }
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
        Column(Modifier.widthIn(max = 510.dp).verticalScroll(rememberScrollState()).padding(28.dp),
            verticalArrangement = Arrangement.spacedBy(18.dp)) {
            Brand(42)
            Eyebrow("Agent Remote")
            Heading("Connect your computer", true)
            Text("Paste a single-use link from your Agent Remote host. Only pair a computer you trust.",
                color = colors.onSurfaceVariant, lineHeight = 23.sp)
            Field(link, "Pairing link")
            Pill(if (remote.pending) "Connecting…" else "Connect", active = true,
                enabled = !remote.pending && link.text.isNotBlank()) { remote.pair(link.text.toString()) }
        }
    }
}

@Composable
private fun Settings(remote: Remote) {
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(22.dp),
        verticalArrangement = Arrangement.spacedBy(20.dp)) {
        Action(Symbol.Back) { remote.home() }
        Eyebrow(if (remote.connected) "Connected" else "Offline", if (remote.connected) colors.secondary else colors.primary)
        Heading(remote.computer.ifEmpty { "Your computer" })
        if (remote.providers.size > 1) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                remote.providers.forEach { name ->
                    Pill(name.displayName(), active = remote.provider == name) { remote.provider = name }
                }
            }
        }
        Eyebrow("Default folder")
        Text(remote.workspace)
        Text("The first project keyword in a new request selects its folder. Replies stay in the original thread.", color = colors.onSurfaceVariant)
        Text("Tap the field to type or the mic to dictate through ChatGPT. If you already have a draft, tap the square to review the combined message or the arrow to send.",
            color = colors.onSurfaceVariant)
        Pill("Disconnect device", enabled = !remote.pending) { remote.disconnect() }
    }
}
