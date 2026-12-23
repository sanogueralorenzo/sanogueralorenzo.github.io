package remote.conversation

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*
import remote.composer.Composer

@Composable
fun Conversation(remote: Remote, wide: Boolean) {
    val turn = remote.sending ?: remote.turn
    val destination = remote.destination?.takeIf { turn == null }
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 720.dp).fillMaxWidth().padding(horizontal = 6.dp, vertical = 7.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Action(Symbol.Back, !remote.pending) { remote.home() }
            if (destination != null) {
                Column(Modifier.weight(1f).padding(start = 6.dp, end = 18.dp)) {
                    Text(destination.name, fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
                        maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        ProviderMark(destination.provider)
                        Text(remote.providers[destination.provider] ?: destination.provider.displayName(), fontSize = 13.sp, color = colors.onSurfaceVariant)
                    }
                }
            } else Spacer(Modifier.weight(1f))
            if (turn?.canStop == true) TextButton(enabled = remote.connected && !remote.pending,
                onClick = { remote.command("stop") }) {
                Glyph(Symbol.Stop, colors.primary, 16)
                Spacer(Modifier.width(5.dp))
                Text("Stop")
            }
        }
        Box(Modifier.weight(1f).widthIn(max = 680.dp).fillMaxWidth()) {
            if (destination != null) return@Box
            if (turn == null) {
                if (remote.loading) Loading(Modifier.align(Alignment.Center))
                else Text("No messages yet.", Modifier.padding(24.dp), color = colors.onSurfaceVariant)
            } else key(remote.key, turn.id) {
                Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())
                    .padding(horizontal = if (wide) 40.dp else 23.dp, vertical = if (wide) 32.dp else 12.dp)) {
                    if (remote.writerConflict && remote.sending == null) {
                        Text("Started separately because the original is in use.", color = colors.onSurfaceVariant, fontSize = 14.sp)
                        Spacer(Modifier.height(16.dp))
                    }
                    if (turn.question.isNotBlank()) SelectionContainer {
                        var expanded by remember { mutableStateOf(false) }
                        val prompt = turn.question.substringBefore("\nShared file: ").trim()
                        Message(prompt) {
                            Text(it, Modifier.clickable { expanded = !expanded },
                                maxLines = if (expanded) Int.MAX_VALUE else 3, overflow = TextOverflow.Ellipsis,
                                fontSize = 18.sp, lineHeight = 25.sp, color = colors.onSurfaceVariant)
                        }
                    }
                    turn.steers.forEach { correction ->
                        Spacer(Modifier.height(12.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text("↳", color = colors.primary, fontSize = 19.sp)
                            Column { SelectionContainer { Message(correction) { Text(it, fontSize = 17.sp, lineHeight = 24.sp) } } }
                        }
                    }
                    Spacer(Modifier.height(32.dp))
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                        Brand(20)
                        Text(when {
                            remote.sending != null -> "Sending…"
                            turn.approval != null -> "Needs approval"
                            remote.selected?.waiting == true -> "Waiting for input in Codex"
                            turn.queued -> "Working · Message queued"
                            turn.busy -> "Working…"
                            turn.stopped -> "Stopped"
                            turn.error.isNotBlank() -> "Interrupted"
                            else -> ""
                        }, color = colors.onSurfaceVariant, fontSize = 13.sp)
                    }
                    Spacer(Modifier.height(12.dp))
                    if (turn.answer.isNotEmpty()) SelectionContainer {
                        Message(turn.answer) { body ->
                            if (!turn.busy && body.length < 120 && body.none { it in "*/#`\n" }) Heading(body, wide)
                            else Answer(body)
                        }
                    }
                    if (turn.error.isNotEmpty()) Text(turn.error, color = colors.error)
                    if (!turn.busy && turn.answer.isEmpty() && turn.error.isBlank() && !turn.stopped) {
                        Text("No reply in this turn.", color = colors.onSurfaceVariant)
                    }
                }
            }
        }
        if (turn?.approval != null) {
            Column(Modifier.widthIn(max = 640.dp).fillMaxWidth().background(colors.surfaceVariant).padding(16.dp)) {
                Text(turn.approval, Modifier.heightIn(max = 160.dp).verticalScroll(rememberScrollState()))
                Row(Modifier.padding(top = 12.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Pill("Decline") { remote.command("approve") }
                    Pill("Allow once", active = true) { remote.command("approve", allow = true) }
                }
            }
        }
        if (!remote.pending && !remote.loading) Composer(remote)
    }
}
