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
    if (goal != null) {
        val edit = { editingGoal = goal }
        val (label, action) = when (goal.status) {
            "active" -> "Pause" to { remote.changeGoal("pauseGoal", goal) }
            "complete" -> "Done" to edit
            else -> "Resume" to { remote.changeGoal("resumeGoal", goal) }
        }
        ComposerRow(Symbol.Goal, goal.objective, enabled, label, action, edit = edit)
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
        val close = { editingMessage = null }
        val current = queue.find { it.id == message.id }
        val changed = when (current) {
            message -> null
            null -> "This message is no longer queued."
            else -> "This message was edited elsewhere."
        }
        EditDialog(remote, "Edit queued message", message.text, changed, dismiss = close,
            save = { remote.changeQueue("editQueued", message, it, close) })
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
        val close = { editingGoal = null }
        val changed = if (goal != current) "This goal changed while you were editing." else null
        EditDialog(remote, title, current.objective, changed, dismiss = close,
            save = if (current.status == "complete") null else ({ remote.changeGoal("editGoal", current, it, close) }),
            end = { remote.changeGoal("clearGoal", current, onSuccess = close) })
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
private fun EditDialog(remote: Remote, title: String, original: String, changed: String?, dismiss: () -> Unit,
    save: ((String) -> Unit)?, end: (() -> Unit)? = null) {
    val focus = remember { FocusRequester() }
    var field by remember { mutableStateOf(TextFieldValue(original, TextRange(original.length))) }
    val text = field.text.trim()
    var ending by remember { mutableStateOf(false) }
    var submitted by remember { mutableStateOf(false) }
    val enabled = !remote.pending
    val error = changed ?: remote.notice.takeIf { submitted && it.isNotEmpty() }
    val canSave = enabled && text.length in 1..32000 && text != original
    AlertDialog(
        onDismissRequest = { if (enabled) dismiss() },
        containerColor = colors.surface,
        title = { Text(if (ending) "End this goal?" else title) },
        text = {
            Column {
                if (ending) {
                    Text("Codex will stop pursuing this goal. The current turn can still finish.")
                } else {
                    if (save != null) LaunchedEffect(Unit) { focus.requestFocus() }
                    OutlinedTextField(field, { field = it }, Modifier.fillMaxWidth().focusRequester(focus),
                        readOnly = save == null || !enabled, minLines = 3, maxLines = 7)
                    if (end != null && changed == null) TextButton(enabled = enabled, onClick = { ending = true }) {
                        Text("End goal", color = colors.error)
                    }
                }
                if (error != null) Text(error, Modifier.padding(top = 8.dp), color = colors.error, fontSize = 14.sp)
            }
        },
        dismissButton = {
            TextButton(enabled = enabled, onClick = dismiss) { Text(if (save == null && !ending) "Close" else "Cancel") }
        },
        confirmButton = {
            when {
                changed != null -> if (end == null && remote.editor.empty) {
                    TextButton(enabled = canSave, onClick = {
                        remote.editor.text = text
                        dismiss()
                    }) { Text("Use as draft") }
                }
                ending -> TextButton(enabled = enabled, onClick = {
                    submitted = true
                    end?.invoke()
                }) { Text("End goal", color = colors.error) }
                save != null -> TextButton(enabled = canSave, onClick = {
                    submitted = true
                    save(text)
                }) { Text("Save") }
            }
        })
}
