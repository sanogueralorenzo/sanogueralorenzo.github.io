package remote.composer

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*

private val CommandStyle = TextStyle(fontSize = 14.sp, lineHeight = 18.sp, fontWeight = FontWeight.Medium)

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun NewConversation(remote: Remote) {
    var open by remember(remote.key) { mutableStateOf(false) }
    val focus = LocalFocusManager.current
    Action(Symbol.New, remote.canPickProject) {
        focus.clearFocus()
        open = true
    }
    if (!open) return
    ModalBottomSheet(
        onDismissRequest = { open = false },
        sheetState = rememberBottomSheetState(
            initialValue = SheetValue.Hidden,
            enabledValues = setOf(SheetValue.Hidden, SheetValue.Expanded)
        ),
        sheetMaxWidth = 520.dp,
        containerColor = colors.surface,
        dragHandle = null
    ) {
        Row(Modifier.fillMaxWidth().padding(start = 20.dp, top = 6.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Text("New conversation", Modifier.weight(1f), fontSize = 19.sp, fontWeight = FontWeight.SemiBold)
            Action(Symbol.Close) { open = false }
        }
        if (remote.directory.projects.isEmpty()) {
            LaunchedEffect(Unit) {
                remote.loadProjects()
                if (remote.directory.projects.isEmpty()) open = false
            }
            Box(Modifier.fillMaxWidth().height(120.dp), contentAlignment = Alignment.Center) {
                CircularProgressIndicator(Modifier.size(24.dp), strokeWidth = 2.dp)
            }
        } else {
            Projects(remote) { open = false }
        }
    }
}

@Composable
private fun Projects(remote: Remote, dismiss: () -> Unit) {
    BoxWithConstraints(Modifier.fillMaxWidth().padding(horizontal = 20.dp)) {
        val measure = rememberTextMeasurer()
        val gap = 8.dp
        val columns = with(LocalDensity.current) {
            val longest = remote.providers.values.maxOfOrNull { measure.measure(it, CommandStyle).size.width.toDp() } ?: 0.dp
            ((maxWidth + gap) / (longest + 38.dp + gap)).toInt().coerceAtLeast(1)
        }
        LazyColumn(contentPadding = PaddingValues(top = 6.dp, bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp)) {
            items(remote.directory.projects, key = { it.id }) { project ->
                Column {
                    Text(project.name, fontSize = 15.sp, lineHeight = 20.sp, fontWeight = FontWeight.Medium,
                        maxLines = 2, overflow = TextOverflow.Ellipsis)
                    FlowRow(Modifier.fillMaxWidth(), maxItemsInEachRow = columns, horizontalArrangement = Arrangement.spacedBy(gap)) {
                        for ((provider, label) in remote.providers) {
                            StartButton(project, label, provider, remote.canStart(provider), Modifier.weight(1f)) {
                                dismiss()
                                remote.startProject(project, provider)
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun StartButton(project: Project, label: String, provider: String, enabled: Boolean, modifier: Modifier, start: () -> Unit) {
    Row(modifier.heightIn(min = 48.dp).alpha(if (enabled) 1f else .45f)
        .clip(CircleShape)
        .semantics { contentDescription = "New $label conversation in ${project.name}" }
        .clickable(enabled = enabled, role = Role.Button, onClick = start)
        .padding(vertical = 7.dp).background(colors.surfaceVariant, CircleShape)
        .padding(horizontal = 5.dp, vertical = 3.dp), verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(5.dp, Alignment.CenterHorizontally)) {
        ProviderMark(provider)
        Text(label, Modifier.weight(1f, fill = false), style = CommandStyle)
    }
}
