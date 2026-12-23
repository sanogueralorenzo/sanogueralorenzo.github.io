package remote

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun App(remote: Remote) = Theme {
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
                if (!remote.connected && remote.screen != Screen.Settings) {
                    Text(if (remote.computer.isEmpty()) "Connecting…" else "Reconnecting…   Tap to retry",
                        Modifier.fillMaxWidth().background(colors.secondaryContainer)
                            .clickable { remote.refresh() }.padding(14.dp), fontSize = 13.sp)
                }
                BoxWithConstraints(Modifier.fillMaxSize()) {
                    val wide = maxWidth >= 780.dp
                    Row {
                        if (wide || remote.screen == Screen.Sessions) {
                            Sessions(remote, if (wide) Modifier.width(310.dp) else Modifier.fillMaxWidth(), wide)
                        }
                        if (wide) VerticalDivider(color = colors.outlineVariant)
                        when (remote.screen) {
                            Screen.New -> NewSession(remote, wide)
                            Screen.Turn -> Conversation(remote, wide)
                            Screen.Settings -> Settings(remote)
                            Screen.Sessions -> if (wide) Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                                Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(20.dp)) {
                                    Glyph(Symbol.Brand, colors.primary, 42)
                                    Heading("Pick a session")
                                    Pill("New session", active = true, enabled = remote.providers.isNotEmpty()) { remote.navigate(Screen.New) }
                                }
                            }
                            else -> Unit
                        }
                    }
                }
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
            Glyph(Symbol.Brand, colors.primary, 36)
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
        Action(Symbol.Back) { remote.navigate(Screen.Sessions) }
        Eyebrow(if (remote.connected) "Connected" else "Offline", if (remote.connected) colors.secondary else colors.primary)
        Heading(remote.computer.ifEmpty { "Your computer" })
        Text(remote.providers.joinToString("   ·   ") { it.displayName() }.ifEmpty { "No agents available" })
        Text("Agent Remote shows only the latest turn. Unsent drafts stay in memory on this device. Your computer keeps the full session history.",
            color = colors.onSurfaceVariant)
        Text("Dictation sends a recording to your computer for transcription through your ChatGPT account. Review the text before sending.",
            color = colors.onSurfaceVariant)
        Pill("Disconnect device", enabled = !remote.pending) { remote.disconnect() }
    }
}
