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
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.put
import remote.*
import kotlin.uuid.Uuid

@Composable
internal fun ComposerRows(remote: Remote) {
    val turn = remote.displayedTurn
    val queue = turn?.queue.orEmpty()
    val goal = remote.goal
    val recovery = remote.recovery
    if (goal == null && queue.isEmpty() && recovery == null) return
    Column(Modifier.fillMaxWidth()) {
        if (goal != null) GoalRow(remote, goal)
        if (recovery != null) RecoveryRow(remote, recovery)
        if (queue.isNotEmpty()) {
            LazyColumn(Modifier.fillMaxWidth().heightIn(max = 144.dp)) {
                items(queue, key = { it.id }) { message ->
                    QueueRow(remote, message, turn?.canStop == true && recovery == null)
                }
            }
        }
    }
}

@Composable
private fun RecoveryRow(remote: Remote, message: QueuedMessage) {
    var reviewing by remember(message.id) { mutableStateOf(false) }
    ComposerRow(Symbol.Send, message.text, remote.canSubmit, "Review", { reviewing = true })
    if (!reviewing) return
    val turn = remote.activeTurn
    AlertDialog(
        onDismissRequest = { reviewing = false },
        containerColor = colors.surface,
        title = { Text("Delivery unconfirmed") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Text("Check the conversation and queue before sending again. Dismiss removes only this copy.")
                Text(message.text, maxLines = 6, overflow = TextOverflow.Ellipsis)
            }
        },
        dismissButton = {
            TextButton(enabled = remote.canSubmit, onClick = {
                remote.turnAction("dismissSteer") { put("recoveryId", message.id) }
                reviewing = false
            }) { Text("Dismiss") }
        },
        confirmButton = {
            TextButton(enabled = remote.canSubmit, onClick = {
                remote.turnAction(if (turn == null) "send" else "queue") {
                    put("recoveryId", message.id)
                    put("request", Uuid.random().toString())
                    if (turn != null) put("turn", turn.id)
                }
                reviewing = false
            }) { Text(if (turn == null) "Send again" else "Queue again") }
        })
}

@Composable
private fun QueueRow(remote: Remote, message: QueuedMessage, canSteer: Boolean) {
    var editing by remember(message) { mutableStateOf(false) }
    ComposerRow(Symbol.Working, message.text, remote.canSubmit && message.id.isNotEmpty(),
        if (canSteer) "Steer" else null,
        { remote.changeQueue("steer", message) },
        edit = if (message.editable) ({ editing = true }) else null,
        remove = { remote.changeQueue("removeQueued", message) })
    if (editing) EditDialog("Edit queued message", message.text, maxLength = 32000,
        dismiss = { editing = false }, save = { remote.changeQueue("editQueued", message, it) })
}

private fun Remote.changeQueue(name: String, message: QueuedMessage, text: String? = null) =
    turnAction(name) {
        put("turn", turn?.id ?: throw Problem("That message is no longer queued."))
        put("queuedId", message.id)
        put("expectedText", message.text)
        if (text != null) put("text", text)
    }

@Composable
private fun GoalRow(remote: Remote, goal: Goal) {
    val edit = { remote.goalDetails = goal }
    val (label, action) = when (goal.status) {
        "active" -> "Pause" to { remote.changeGoal("pauseGoal", goal) }
        "complete" -> "Done" to edit
        else -> "Resume" to { remote.changeGoal("resumeGoal", goal) }
    }
    ComposerRow(Symbol.Goal, goal.objective, remote.canSubmit, label, action, edit = edit)
    if (remote.goalDetails == goal) {
        val title = when (goal.status) {
            "active" -> "Active goal"
            "paused" -> "Paused goal"
            "blocked" -> "Blocked goal"
            "budgetLimited" -> "Goal budget reached"
            "usageLimited" -> "Usage limit reached"
            else -> "Completed goal"
        }
        EditDialog(title, goal.objective, maxLength = 4000, dismiss = { remote.goalDetails = null },
            save = if (goal.status == "complete") null else ({ remote.changeGoal("editGoal", goal, it) }),
            end = { remote.changeGoal("clearGoal", goal) })
    }
}

private fun Remote.changeGoal(name: String, expected: Goal, text: String? = null) =
    turnAction(name) {
        put("expectedGoal", Json.encodeToJsonElement(expected))
        if (text != null) put("text", text)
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
private fun EditDialog(title: String, original: String, maxLength: Int, dismiss: () -> Unit,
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
            else if (save != null) TextButton(enabled = text.length in 1..maxLength && text != original,
                onClick = { save(text); dismiss() }) { Text("Save") }
        })
}
