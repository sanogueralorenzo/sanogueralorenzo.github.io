package remote.composer

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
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
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun ComposerMenu(remote: Remote) {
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
        Row(Modifier.fillMaxWidth().padding(top = 6.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically) {
            MenuHeading("New conversation", Modifier.weight(1f))
            Action(Symbol.Close) { open = false }
        }
        val preferred = remote.destination?.provider ?: remote.provider
        var selected by remember { mutableStateOf(preferred) }
        val provider = selected.takeIf(remote::canStart) ?: remote.providers.keys.firstOrNull(remote::canStart)
        Providers(remote, provider) { selected = it }
        Spacer(Modifier.height(8.dp))
        if (remote.directory.projects.isEmpty()) {
            LaunchedEffect(Unit) {
                remote.loadProjects()
                if (remote.directory.projects.isEmpty()) open = false
            }
            Box(Modifier.fillMaxWidth().height(120.dp), contentAlignment = Alignment.Center) {
                CircularProgressIndicator(Modifier.size(24.dp), strokeWidth = 2.dp)
            }
        } else {
            LazyColumn(Modifier.weight(1f, fill = false).fillMaxWidth(), contentPadding = PaddingValues(horizontal = 10.dp)) {
                items(remote.directory.projects, key = { it.id }) { project ->
                    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).clip(CircleShape)
                        .clickable(enabled = provider != null, role = Role.Button) {
                            open = false
                            if (provider != null) remote.startProject(project, provider)
                        }.padding(horizontal = 12.dp, vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        Glyph(Symbol.Folder, colors.onSurfaceVariant, 19)
                        Text(project.name, Modifier.weight(1f), fontSize = 16.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                        Glyph(Symbol.Next, colors.onSurfaceVariant, 16)
                    }
                }
            }
        }
        if (remote.canSetGoal) {
            TextButton(onClick = {
                open = false
                remote.settingGoal = true
            }, modifier = Modifier.padding(horizontal = 12.dp)) {
                Glyph(Symbol.Goal, colors.primary, 18)
                Spacer(Modifier.width(8.dp))
                Text(if (remote.key.isEmpty()) "Set goal" else "Set goal here")
            }
        }
        if (remote.codexTools) {
            HorizontalDivider(Modifier.padding(horizontal = 20.dp).padding(top = 12.dp, bottom = 16.dp),
                color = colors.outlineVariant)
            MenuHeading("Attach to message")
            Spacer(Modifier.height(6.dp))
            FlowRow(Modifier.fillMaxWidth().padding(horizontal = 10.dp)) {
                fun pick(source: Attachment) {
                    open = false
                    remote.pick(source)
                }
                if (remote.cameraAvailable) {
                    Tool(Symbol.Camera) { pick(Attachment.Camera) }
                    Tool(Symbol.Video) { pick(Attachment.Video) }
                }
                Tool(Symbol.Audio) {
                    open = false
                    remote.recordAudio()
                }
                Tool(Symbol.Gallery) { pick(Attachment.Gallery) }
                Tool(Symbol.Files) { pick(Attachment.Files) }
            }
        }
        if (remote.turn?.canStop == true && remote.editor.text.isNotBlank()) {
            TextButton(onClick = {
                open = false
                remote.command("stop")
            }, modifier = Modifier.padding(horizontal = 12.dp)) {
                Glyph(Symbol.Stop, colors.primary, 16)
                Spacer(Modifier.width(6.dp))
                Text("Stop task")
            }
        }
        Spacer(Modifier.height(12.dp))
    }
}

@Composable
private fun FlowRowScope.Tool(icon: Symbol, click: () -> Unit) {
    Column(Modifier.widthIn(min = 60.dp).weight(1f).clip(CircleShape).clickable(role = Role.Button, onClick = click)
        .padding(vertical = 9.dp), horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(5.dp)) {
        Glyph(icon)
        Text(icon.label, fontSize = 13.sp, fontWeight = FontWeight.Medium)
    }
}

@Composable
private fun MenuHeading(title: String, modifier: Modifier = Modifier) {
    Box(modifier.padding(start = 20.dp).semantics(mergeDescendants = true) { heading() }) {
        Eyebrow(title)
    }
}

@Composable
private fun Providers(remote: Remote, selected: String?, select: (String) -> Unit) {
    BoxWithConstraints(Modifier.fillMaxWidth().padding(horizontal = 20.dp)) {
        val measure = rememberTextMeasurer()
        val style = TextStyle(fontSize = 14.sp, fontWeight = FontWeight.Medium)
        val gap = 8.dp
        val columns = with(LocalDensity.current) {
            val longest = remote.providers.values.maxOfOrNull { measure.measure(it, style).size.width.toDp() } ?: 0.dp
            ((maxWidth + gap) / (longest + 38.dp + gap)).toInt().coerceAtLeast(1)
        }
        FlowRow(Modifier.fillMaxWidth().selectableGroup(), maxItemsInEachRow = columns,
            horizontalArrangement = Arrangement.spacedBy(gap)) {
            for ((provider, label) in remote.providers) {
                val active = selected == provider
                val enabled = remote.canStart(provider)
                val tint = if (active) colors.surface else colors.onSurface
                Row(Modifier.weight(1f).heightIn(min = 48.dp).alpha(if (enabled) 1f else .4f)
                    .clip(CircleShape).selectable(active, enabled, Role.RadioButton) { select(provider) }
                    .padding(vertical = 5.dp).background(if (active) colors.onSurface else colors.surfaceVariant, CircleShape)
                    .padding(horizontal = 6.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp, Alignment.CenterHorizontally)) {
                    ProviderMark(provider, tint)
                    Text(label, Modifier.weight(1f, fill = false), style = style, color = tint)
                }
            }
        }
    }
}
