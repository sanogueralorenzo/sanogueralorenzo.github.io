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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.time.Duration.Companion.hours
import remote.*

private enum class Filter { All, Recent, Other }

@Composable
internal fun History(remote: Remote, now: Long, modifier: Modifier) {
    val directory = remote.directory
    val recentHours = remote.recentHours
    var filter by remember { mutableStateOf(Filter.Recent) }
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
                    if (sessions.isEmpty()) continue
                    val showDivider = hasProjects || directory.pinned.isNotEmpty()
                    hasProjects = true
                    val open = project.id !in collapsed
                    item(key = project.id) {
                        if (showDivider) ProjectDivider()
                        ProjectHeader(project, open) {
                            collapsed = if (open) collapsed + project.id else collapsed - project.id
                        }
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
                Text(filter.name, fontSize = 13.sp, lineHeight = 18.sp, fontWeight = FontWeight.Medium, color = if (active) colors.surface else colors.onSurfaceVariant)
            }
        }
    }
}

@Composable
private fun ProjectDivider() {
    HorizontalDivider(Modifier.padding(horizontal = 8.dp, vertical = 4.dp), color = colors.outlineVariant)
}

@Composable
private fun ProjectHeader(project: Project, open: Boolean, toggle: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 44.dp)
        .clickable(onClickLabel = if (open) "Collapse" else "Expand", onClick = toggle)
        .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(project.name, Modifier.weight(1f), fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
            lineHeight = 20.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
        Glyph(if (open) Symbol.Collapse else Symbol.Expand, colors.onSurfaceVariant, 18)
    }
}
