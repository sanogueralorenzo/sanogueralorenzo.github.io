package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

private enum class Panel { Details, Edit, Clear }

private val Goal.label get() = when (status) {
    "active" -> "Active"
    "paused" -> "Paused"
    "blocked" -> "Blocked"
    "usageLimited" -> "Usage limit"
    "budgetLimited" -> "Budget limit"
    "complete" -> "Complete"
    else -> status
}

@Composable
fun GoalIndicator(remote: Remote, goal: Goal) {
    var panel by remember { mutableStateOf<Panel?>(null) }
    val tint = if (goal.status == "active") colors.secondary else colors.onSurfaceVariant
    val enabled = remote.connected && !remote.pending
    Row(Modifier.fillMaxWidth().background(colors.surfaceVariant)
        .clickable { panel = Panel.Details }.heightIn(min = 48.dp).padding(horizontal = 18.dp, vertical = 8.dp),
        horizontalArrangement = Arrangement.spacedBy(9.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(7.dp).background(tint, CircleShape))
        Text("Goal · " + goal.label, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, color = tint)
        Text(goal.objective, Modifier.weight(1f), maxLines = 1, fontSize = 13.sp,
            overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant)
        Glyph(Symbol.GoalDetails, colors.onSurfaceVariant, 16)
    }
    when (panel) {
        Panel.Details -> AlertDialog(
            onDismissRequest = { panel = null }, containerColor = colors.surface,
            title = { Text("Goal · " + goal.label) },
            text = {
                Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(16.dp)) {
                    Text(goal.objective, fontSize = 16.sp, lineHeight = 23.sp, color = colors.onSurface)
                    if (goal.status == "active") Text("Pausing prevents the next turn. Use Stop to interrupt this one.",
                        color = colors.onSurfaceVariant, fontSize = 14.sp)
                    if (goal.status != "complete") {
                        val active = goal.status == "active"
                        Pill(if (active) "Pause goal" else "Resume goal", active = true, enabled = enabled) {
                            remote.changeGoal(if (active) "pauseGoal" else "resumeGoal", goal)
                            panel = null
                        }
                    }
                }
            },
            dismissButton = {
                TextButton(onClick = { panel = Panel.Clear }, enabled = enabled) { Text("Clear", color = colors.error) }
            },
            confirmButton = {
                Row {
                    if (goal.status != "complete") {
                        TextButton(onClick = { panel = Panel.Edit }, enabled = enabled) { Text("Edit") }
                    }
                    TextButton(onClick = { panel = null }) { Text("Done", color = colors.onSurface) }
                }
            }
        )
        Panel.Edit -> {
            val original = remember { goal }
            val field = remember { TextFieldState(original.objective) }
            AlertDialog(onDismissRequest = { panel = null }, containerColor = colors.surface,
                title = { Text("Edit goal") },
                text = {
                    BasicTextField(state = field, lineLimits = TextFieldLineLimits.MultiLine(3, 9),
                        modifier = Modifier.fillMaxWidth().border(1.dp, colors.outlineVariant, RoundedCornerShape(14.dp))
                            .semantics { contentDescription = "Goal objective" }.padding(14.dp),
                        cursorBrush = SolidColor(colors.primary), textStyle = TextStyle(fontSize = 16.sp,
                            lineHeight = 23.sp, color = colors.onSurface))
                },
                dismissButton = { Pill("Cancel") { panel = Panel.Details } },
                confirmButton = {
                    val objective = field.text.toString().trim()
                    Pill("Save", true, enabled && objective.isNotEmpty() && objective != original.objective) {
                        remote.changeGoal("editGoal", original, objective)
                        panel = null
                    }
                })
        }
        Panel.Clear -> {
            val original = remember { goal }
            AlertDialog(onDismissRequest = { panel = null }, containerColor = colors.surface,
                title = { Text("Clear this goal?") },
                text = { Text("Codex will remove the objective. The conversation stays available and any running turn can finish.") },
                dismissButton = { Pill("Cancel") { panel = Panel.Details } },
                confirmButton = { Pill("Clear goal", true, enabled) {
                    remote.changeGoal("clearGoal", original)
                    panel = null
                } })
        }
        null -> Unit
    }
}
