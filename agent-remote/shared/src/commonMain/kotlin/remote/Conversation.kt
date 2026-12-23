package remote

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun Conversation(remote: Remote, wide: Boolean) {
    var editing by remember(remote.key) { mutableStateOf(false) }
    var archiving by remember(remote.key) { mutableStateOf(false) }
    val session = remote.selected
    val turn = remote.turn
    if (archiving) {
        AlertDialog(onDismissRequest = { archiving = false }, containerColor = colors.surface,
            title = { Text("Archive this session?") },
            text = { Text("This moves the session to the Codex archive on your computer.") },
            confirmButton = { Pill("Archive", active = true) { archiving = false; remote.command("archive") } },
            dismissButton = { Pill("Cancel") { archiving = false } })
    }
    if (editing) {
        val title = remember { TextFieldState(session?.title.orEmpty()) }
        AlertDialog(onDismissRequest = { editing = false }, containerColor = colors.surface,
            title = { Text("Session details") }, text = {
                Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
                    Text(session?.cwd.orEmpty(), color = colors.onSurfaceVariant, fontSize = 14.sp)
                    Field(title, "Session name")
                    if (session?.provider == "codex" && !remote.busy) {
                        Pill("Archive session") { editing = false; archiving = true }
                    }
                }
            },
            confirmButton = { Pill("Save", true, title.text.isNotBlank()) { remote.command("rename", title.text.toString()); editing = false } },
            dismissButton = { Pill("Cancel") { editing = false } })
    }
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 6.dp, vertical = 7.dp), verticalAlignment = Alignment.CenterVertically) {
            if (!wide) Action(Symbol.Back) { remote.navigate(Screen.Sessions) }
            Text(session?.title ?: "Session", Modifier.weight(1f).clickable { editing = true }.padding(
                start = if (wide) 18.dp else 2.dp, top = 11.dp, bottom = 11.dp), fontSize = 15.sp,
                fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (wide || remote.turns.size <= 1) Action(Symbol.Edit) { editing = true }
            if (remote.turns.size > 1) {
                Action(Symbol.Earlier, remote.offset < remote.turns.lastIndex) { remote.offset++ }
                Text("${remote.turns.size - remote.offset} / ${remote.turns.size}", fontSize = 12.sp, color = colors.onSurfaceVariant)
                Action(Symbol.Later, remote.offset > 0) { remote.offset-- }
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
                val scroll = rememberScrollState()
                Column(Modifier.fillMaxSize().pointerInput(Unit) {
                    var delta = 0f
                    detectHorizontalDragGestures(
                        onDragStart = { delta = 0f },
                        onHorizontalDrag = { _, amount -> delta += amount },
                        onDragEnd = {
                            if (delta > 68.dp.toPx() && remote.offset < remote.turns.lastIndex) remote.offset++
                            if (delta < -68.dp.toPx() && remote.offset > 0) remote.offset--
                        }
                    )
                }.verticalScroll(scroll).padding(horizontal = if (wide) 40.dp else 23.dp, vertical = if (wide) 46.dp else 32.dp)) {
                    Eyebrow(if (remote.offset == 0) "Latest turn" else "Earlier turn", colors.primary)
                    Spacer(Modifier.height(12.dp))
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
                        Text((session?.provider ?: remote.provider).displayName(), fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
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
        if (remote.offset > 0) {
            Pill("Back to latest") { remote.offset = 0 }
        } else if (turn?.approval != null) {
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
