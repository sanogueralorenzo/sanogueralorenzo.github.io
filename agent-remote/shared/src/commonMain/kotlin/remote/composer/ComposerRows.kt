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
    var editingGoal by remember(remote.key) { mutableStateOf<Goal?>(null) }
    var editingMessage by remember(remote.key) { mutableStateOf<QueuedMessage?>(null) }
    if (remote.settingGoal) {
        ComposerRow(Symbol.Goal, if (remote.key.isEmpty()) "Goal in a new conversation" else "Set a goal",
            enabled, "Cancel", { remote.settingGoal = false })
    } else if (goal != null) {
        val active = goal.status == "active"
        val complete = goal.status == "complete"
        val label = when (goal.status) {
            "active" -> "Pause"
            "complete" -> "Done"
            else -> "Resume"
        }
        ComposerRow(Symbol.Goal, goal.objective, enabled, label, {
            if (complete) editingGoal = goal
            else remote.changeGoal(if (active) "pauseGoal" else "resumeGoal", goal)
        }, edit = { editingGoal = goal })
    }
    if (queue.isNotEmpty()) {
        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 144.dp)) {
            items(queue, key = { it.id }) { message ->
                ComposerRow(Symbol.Working, message.text, enabled && message.id.isNotEmpty(),
                    if (turn?.canStop == true) "Steer" else null,
                    { remote.changeQueue("steer", message) },
                    edit = if (message.editable) ({ editingMessage = message }) else null,
                    remove = { remote.changeQueue("removeQueued", message) })
            }
        }
    }
    editingMessage?.let { message ->
        EditDialog("Edit queued message", message.text, dismiss = { editingMessage = null },
            save = { remote.changeQueue("editQueued", message, it) })
    }
    editingGoal?.let { current ->
        val title = when (current.status) {
            "active" -> "Active goal"
            "paused" -> "Paused goal"
            "blocked" -> "Blocked goal"
            "budgetLimited" -> "Goal budget reached"
            "usageLimited" -> "Usage limit reached"
            else -> "Completed goal"
        }
        EditDialog(title, current.objective, dismiss = { editingGoal = null },
            save = if (current.status == "complete") null else ({ remote.changeGoal("editGoal", current, it) }),
            end = { remote.changeGoal("clearGoal", current) })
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
            Glyph(icon, if (icon == Symbol.Goal) colors.primary else colors.onSurfaceVariant, 17)
            Text(text, maxLines = 1, overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant, fontSize = 14.sp)
        }
        if (label != null) TextButton(enabled = enabled, onClick = action) {
            Text(label, fontSize = 14.sp, fontWeight = FontWeight.Medium)
        }
        if (remove != null) Action(Symbol.Delete, enabled, onClick = remove)
    }
}

@Composable
private fun EditDialog(title: String, original: String, dismiss: () -> Unit, save: ((String) -> Unit)?, end: (() -> Unit)? = null) {
    val focus = remember { FocusRequester() }
    var field by remember { mutableStateOf(TextFieldValue(original, TextRange(original.length))) }
    val text = field.text.trim()
    var ending by remember { mutableStateOf(false) }
    AlertDialog(onDismissRequest = dismiss, containerColor = colors.surface,
        title = { Text(if (ending) "End this goal?" else title) },
        text = {
            if (ending) Text("Codex will stop pursuing this goal. The current turn can still finish.")
            else Column {
                if (save != null) LaunchedEffect(Unit) { focus.requestFocus() }
                OutlinedTextField(field, { field = it }, Modifier.fillMaxWidth().focusRequester(focus),
                    readOnly = save == null, minLines = 3, maxLines = 7)
                if (end != null) TextButton(onClick = { ending = true }) {
                    Text("End goal", color = colors.error)
                }
            }
        },
        dismissButton = { TextButton(onClick = dismiss) { Text(if (save == null && !ending) "Close" else "Cancel") } },
        confirmButton = {
            if (ending) TextButton(onClick = { end?.invoke(); dismiss() }) { Text("End goal", color = colors.error) }
            else if (save != null) TextButton(enabled = text.length in 1..32000 && text != original,
                onClick = { save(text); dismiss() }) { Text("Save") }
        })
}
