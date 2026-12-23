package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay

@Composable
fun Home(remote: Remote) {
    val listening = remote.mic == Mic.On
    val idle = remote.mic == Mic.Off && !remote.pending
    val enabled = remote.connected && remote.provider in remote.providers
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 680.dp).fillMaxWidth().padding(start = 23.dp, top = 12.dp, end = 12.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Glyph(Symbol.Brand, colors.primary, 22)
            Text("Agent Remote", Modifier.weight(1f), fontWeight = FontWeight.SemiBold, fontSize = 18.sp)
            Action(Symbol.Settings, !remote.pending) { remote.settings() }
        }
        Box(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState()).padding(20.dp),
            contentAlignment = Alignment.Center) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                val title = when {
                    remote.pending -> "Finding the thread…"
                    remote.mic == Mic.Transcribing -> "Transcribing…"
                    remote.mic == Mic.Starting -> "Starting mic…"
                    listening -> "Listening…"
                    !remote.connected -> "Connecting…"
                    !enabled -> "Codex unavailable"
                    else -> "What’s next?"
                }
                Heading(title)
                Spacer(Modifier.height(32.dp))
                if (listening || idle) {
                    val accent = if (listening) colors.primary else colors.onSurface
                    val label = if (listening) "Send request" else "Start listening"
                    Box(Modifier.size(152.dp).background(accent.copy(.05f), CircleShape), contentAlignment = Alignment.Center) {
                        Box(Modifier.size(124.dp).background(accent.copy(.10f), CircleShape), contentAlignment = Alignment.Center) {
                            Box(Modifier.size(96.dp).clip(CircleShape).background(accent)
                                .semantics { contentDescription = label }
                                .clickable(enabled = listening || enabled) { remote.dictate() }, contentAlignment = Alignment.Center) {
                                Glyph(if (listening) Symbol.Send else Symbol.Mic, colors.surface, 40)
                            }
                        }
                    }
                    Spacer(Modifier.height(22.dp))
                    var seconds by remember(listening) { mutableIntStateOf(0) }
                    LaunchedEffect(listening) { while (listening) { delay(1000); seconds++ } }
                    val time = "${seconds / 60}:${(seconds % 60).toString().padStart(2, '0')}"
                    Text(if (listening) "Tap to send   ·   $time" else "Tap to speak", color = colors.onSurfaceVariant)
                } else {
                    CircularProgressIndicator(color = colors.primary)
                    remote.turn?.let {
                        Text(it.question, Modifier.widthIn(max = 480.dp).padding(top = 28.dp), maxLines = 4,
                            overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant)
                    }
                }
            }
        }
        if (remote.mic != Mic.Off) {
            Box(Modifier.padding(bottom = 24.dp)) { Pill("Cancel") { remote.cancelVoice() } }
        } else if (!remote.pending) Composer(remote)
    }
}
