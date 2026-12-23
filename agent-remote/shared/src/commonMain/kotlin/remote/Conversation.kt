package remote

import androidx.compose.foundation.background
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

@Composable
fun Conversation(remote: Remote, wide: Boolean) {
    val session = remote.selected ?: return
    val turn = remote.turn
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 720.dp).fillMaxWidth().padding(horizontal = 6.dp, vertical = 7.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Action(Symbol.Back) { remote.home() }
            Column(Modifier.weight(1f).padding(horizontal = 8.dp)) {
                val title = when {
                    remote.writerConflict -> "New thread · Original in use elsewhere"
                    session.title == turn?.question -> session.provider.displayName()
                    else -> session.title
                }
                Text(title, fontSize = 15.sp, fontWeight = FontWeight.SemiBold, maxLines = 1,
                    overflow = TextOverflow.Ellipsis)
                Text(session.cwd, fontSize = 12.sp, color = colors.onSurfaceVariant, maxLines = 1,
                    overflow = TextOverflow.Ellipsis)
            }
        }
        HorizontalDivider(color = colors.outlineVariant)
        remote.goal?.let { goal ->
            key(remote.key, goal.createdAt) { GoalIndicator(remote, goal) }
        }
        Box(Modifier.weight(1f).widthIn(max = 680.dp).fillMaxWidth()) {
            if (turn == null) {
                if (remote.loading) LinearProgressIndicator(Modifier.fillMaxWidth(), color = colors.primary)
                else Text("No messages yet.", Modifier.padding(24.dp), color = colors.onSurfaceVariant)
            } else key(remote.key, turn.id) {
                Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())
                    .padding(horizontal = if (wide) 40.dp else 23.dp, vertical = if (wide) 46.dp else 32.dp)) {
                    SelectionContainer {
                        if (turn.question.length < 145) Heading(turn.question, wide)
                        else Text(turn.question, fontSize = 22.sp, lineHeight = 30.sp)
                    }
                    turn.steers.forEach { correction ->
                        Spacer(Modifier.height(12.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text("↳", color = colors.primary, fontSize = 19.sp)
                            SelectionContainer { Text(correction, fontSize = 17.sp, lineHeight = 24.sp) }
                        }
                    }
                    Spacer(Modifier.height(32.dp))
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                        Glyph(Symbol.Brand, colors.primary, 16)
                        Text(session.provider.displayName(), fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                        Text(when {
                            turn.approval != null -> "Needs approval"
                            turn.busy -> "Working…"
                            turn.stopped -> "Stopped"
                            turn.error.isNotBlank() -> "Interrupted"
                            else -> ""
                        }, color = colors.onSurfaceVariant, fontSize = 13.sp)
                    }
                    Spacer(Modifier.height(12.dp))
                    if (turn.busy && turn.answer.isEmpty()) LinearProgressIndicator(Modifier.width(90.dp).height(2.dp), color = colors.primary)
                    if (turn.answer.isNotEmpty()) SelectionContainer { Answer(turn.answer) }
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
        Composer(remote)
    }
}
