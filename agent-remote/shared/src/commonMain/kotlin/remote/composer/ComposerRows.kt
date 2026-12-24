package remote.composer

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*

@Composable
internal fun ComposerRows(remote: Remote) {
    val turn = remote.sending ?: remote.turn
    val queue = turn?.queue.orEmpty()
    val goal = remote.goal
    val enabled = remote.canSubmit
    if (goal == null && queue.isEmpty()) return
    Column(Modifier.fillMaxWidth()) {
        if (goal != null) GoalRow(remote, goal, enabled)
        if (queue.isNotEmpty()) {
            LazyColumn(Modifier.fillMaxWidth().heightIn(max = 144.dp)) {
                items(queue, key = { it.id }) { message ->
                    var editing by remember(message) { mutableStateOf(false) }
                    ComposerRow(Symbol.Working, message.text, enabled && message.id.isNotEmpty(),
                        if (turn?.canStop == true) "Steer" else null,
                        { remote.changeQueue("steer", message) },
                        edit = if (message.editable) ({ editing = true }) else null,
                        remove = { remote.changeQueue("removeQueued", message) })
                    if (editing) EditDialog("Edit queued message", message.text, dismiss = { editing = false },
                        save = { remote.changeQueue("editQueued", message, it) })
                }
            }
        }
    }
}

@Composable
private fun GoalRow(remote: Remote, goal: Goal, enabled: Boolean) {
    var editing by remember(remote.key, goal) { mutableStateOf(false) }
    val edit = { editing = true }
    val (label, action) = when (goal.status) {
        "active" -> "Pause" to { remote.changeGoal("pauseGoal", goal) }
        "complete" -> "Done" to edit
        else -> "Resume" to { remote.changeGoal("resumeGoal", goal) }
    }
    ComposerRow(Symbol.Goal, goal.objective, enabled, label, action, edit = edit)
    if (editing) {
        val title = when (goal.status) {
            "active" -> "Active goal"
            "paused" -> "Paused goal"
            "blocked" -> "Blocked goal"
            "budgetLimited" -> "Goal budget reached"
            "usageLimited" -> "Usage limit reached"
            else -> "Completed goal"
        }
        EditDialog(title, goal.objective, dismiss = { editing = false },
            save = if (goal.status == "complete") null else ({ remote.changeGoal("editGoal", goal, it) }),
            end = { remote.changeGoal("clearGoal", goal) })
    }
}

@Composable
private fun ComposerRow(icon: Symbol, text: String, enabled: Boolean, label: String?, action: () -> Unit,
    edit: (() -> Unit)? = null, remove: (() -> Unit)? = null) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Row(Modifier.weight(1f).heightIn(min = 48.dp)
            .then(if (edit != null) Modifier.clickable(enabled, role = Role.Button, onClickLabel = "Edit", onClick = edit) else Modifier)
            .padding(start = 12.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Glyph(icon, colors.onSurfaceVariant, 16)
            Text(text, maxLines = 1, overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant, fontSize = 14.sp)
        }
        if (remove != null) IconButton(onClick = remove, enabled = enabled,
            modifier = Modifier.semantics { contentDescription = Symbol.Delete.label },
            colors = IconButtonDefaults.iconButtonColors(contentColor = colors.onSurfaceVariant)) {
            Glyph(Symbol.Delete, LocalContentColor.current, 18)
        }
        if (label != null) TextButton(enabled = enabled, onClick = action,
            modifier = Modifier.widthIn(min = 72.dp),
            colors = ButtonDefaults.textButtonColors(contentColor = colors.onSurface)) {
            Text(label, fontSize = 13.sp, fontWeight = FontWeight.Medium)
        }
    }
}

@Composable
private fun EditDialog(title: String, original: String, dismiss: () -> Unit,
    save: ((String) -> Unit)?, end: (() -> Unit)? = null) {
    val focus = remember { FocusRequester() }
    var field by remember { mutableStateOf(TextFieldValue(original, TextRange(original.length))) }
    val text = field.text.trim()
    var ending by remember { mutableStateOf(false) }
    AlertDialog(
        onDismissRequest = dismiss,
        containerColor = colors.surface,
        title = { Text(if (ending) "End this goal?" else title) },
        text = {
            Column {
                if (ending) {
                    Text("Codex will stop pursuing this goal. The current turn can still finish.")
                } else {
                    if (save != null) LaunchedEffect(Unit) { focus.requestFocus() }
                    OutlinedTextField(field, { field = it }, Modifier.fillMaxWidth().focusRequester(focus),
                        readOnly = save == null, minLines = 3, maxLines = 7)
                    if (end != null) TextButton(onClick = { ending = true }) {
                        Text("End goal", color = colors.error)
                    }
                }
            }
        },
        dismissButton = {
            TextButton(onClick = dismiss) { Text(if (save == null && !ending) "Close" else "Cancel") }
        },
        confirmButton = {
            if (ending) TextButton(onClick = { end?.invoke(); dismiss() }) { Text("End goal", color = colors.error) }
            else if (save != null) TextButton(enabled = text.length in 1..32000 && text != original,
                onClick = { save(text); dismiss() }) { Text("Save") }
        })
}
