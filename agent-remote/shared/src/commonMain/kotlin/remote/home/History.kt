package remote.home

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.time.Duration.Companion.hours
import remote.*

private enum class Filter { All, Recent, Other }

private val CommandGap = 8.dp
private val CommandStyle = TextStyle(fontSize = 13.sp, lineHeight = 18.sp, fontWeight = FontWeight.Medium)

@Composable
internal fun History(remote: Remote, now: Long, width: Dp, modifier: Modifier) {
    val directory = remote.directory
    val recentHours = remote.recentHours
    var filter by remember { mutableStateOf(if (directory.latest.isEmpty()) Filter.All else Filter.Recent) }
    val measure = rememberTextMeasurer()
    val density = LocalDensity.current
    val columns = remember(remote.providers, width, measure, density) {
        with(density) {
            fun textWidth(text: String) = measure.measure(text, CommandStyle).size.width.toDp()
            val space = width - textWidth("New") - 28.dp
            val cell = (remote.providers.values.maxOfOrNull { textWidth(it) } ?: 0.dp) + 38.dp
            ((space + CommandGap) / (cell + CommandGap)).toInt().coerceAtLeast(1)
        }
    }
    Column(modifier) {
        key(filter) {
            val cutoff = now - recentHours.hours.inWholeMilliseconds
            fun visible(sessions: List<Session>) = if (filter == Filter.All) sessions else sessions.takeWhile { it.updated > cutoff }
            var collapsed by remember { mutableStateOf(emptySet<String>()) }
            LazyColumn(Modifier.fillMaxWidth().weight(1f)) {
                if (filter == Filter.Other) {
                    if (directory.other.isEmpty()) item { EmptyHistory("No other conversations") }
                    items(directory.other, key = { it.key }) { Shortcut(remote, it, now) }
                    return@LazyColumn
                }
                if (directory.pinned.isNotEmpty()) {
                    item { Box(Modifier.padding(8.dp)) { Eyebrow("Pinned", colors.primary) } }
                    items(directory.pinned, key = { it.key }) { Shortcut(remote, it, now) }
                }
                var hasProjects = false
                for (project in directory.projects) {
                    val sessions = visible(project.sessions)
                    if (sessions.isEmpty() && filter == Filter.Recent) continue
                    val showDivider = hasProjects || directory.pinned.isNotEmpty()
                    hasProjects = true
                    val open = project.id !in collapsed
                    item(key = project.id) {
                        if (showDivider) ProjectDivider()
                        ProjectHeader(project, sessions.isNotEmpty(), open) {
                            collapsed = if (open) collapsed + project.id else collapsed - project.id
                        }
                        if (remote.providers.isNotEmpty()) NewConversation(remote, project, columns)
                    }
                    if (open) items(sessions, key = { it.key }) { Shortcut(remote, it, now) }
                }
                val other = visible(directory.other)
                if (other.isNotEmpty()) {
                    item {
                        if (hasProjects || directory.pinned.isNotEmpty()) ProjectDivider()
                        Box(Modifier.padding(8.dp)) { Eyebrow("Other") }
                    }
                    items(other, key = { it.key }) { Shortcut(remote, it, now) }
                } else if (!hasProjects && directory.pinned.isEmpty()) {
                    item { EmptyHistory("No conversations in the last $recentHours hours") }
                }
            }
        }
        HorizontalDivider(Modifier.padding(horizontal = 8.dp), color = colors.outlineVariant)
        Filters(filter) { filter = it }
    }
}

@Composable
private fun EmptyHistory(text: String) {
    Text(text, Modifier.padding(8.dp), color = colors.onSurfaceVariant, fontSize = 14.sp)
}

@Composable
private fun Filters(selected: Filter, select: (Filter) -> Unit) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp).selectableGroup(),
        verticalAlignment = Alignment.CenterVertically) {
        for (filter in Filter.entries) {
            val active = selected == filter
            Box(Modifier.weight(1f)
                .heightIn(min = 48.dp).clip(CircleShape)
                .selectable(active, role = Role.Tab) { select(filter) }
                .padding(vertical = 7.dp)
                .then(if (active) Modifier.background(colors.onSurface, CircleShape) else Modifier),
                contentAlignment = Alignment.Center) {
                Text(filter.name, style = CommandStyle, color = if (active) colors.surface else colors.onSurfaceVariant)
            }
        }
    }
}

@Composable
private fun ProjectDivider() {
    HorizontalDivider(Modifier.padding(horizontal = 8.dp, vertical = 4.dp), color = colors.outlineVariant)
}

@Composable
private fun ProjectHeader(project: Project, hasSessions: Boolean, open: Boolean, toggle: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 44.dp)
        .then(if (hasSessions) Modifier.clickable(onClickLabel = if (open) "Collapse" else "Expand", onClick = toggle) else Modifier)
        .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(project.name, Modifier.weight(1f), fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
            lineHeight = 20.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
        if (hasSessions) Glyph(if (open) Symbol.Collapse else Symbol.Expand, colors.onSurfaceVariant, 18)
    }
}

@Composable
private fun NewConversation(remote: Remote, project: Project, columns: Int) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp)) {
        Box(Modifier.heightIn(min = 48.dp).padding(end = 12.dp), contentAlignment = Alignment.Center) {
            Text("New", style = CommandStyle, color = colors.onSurfaceVariant)
        }
        FlowRow(Modifier.weight(1f), maxItemsInEachRow = columns, horizontalArrangement = Arrangement.spacedBy(CommandGap)) {
            for ((provider, label) in remote.providers) {
                StartButton(remote, project, provider, label, Modifier.weight(1f))
            }
        }
    }
}

@Composable
private fun StartButton(remote: Remote, project: Project, provider: String, label: String, modifier: Modifier) {
    val enabled = remote.canStart(provider)
    Row(modifier.heightIn(min = 48.dp).alpha(if (enabled) 1f else .45f)
        .clip(CircleShape)
        .semantics { contentDescription = "New $label conversation in ${project.name}" }
        .clickable(enabled = enabled, role = Role.Button) { remote.startProject(project, provider) }
        .padding(vertical = 7.dp).background(colors.surfaceVariant, CircleShape)
        .padding(horizontal = 5.dp, vertical = 3.dp), verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(5.dp, Alignment.CenterHorizontally)) {
        ProviderMark(provider)
        Text(label, Modifier.weight(1f, fill = false), style = CommandStyle)
    }
}
