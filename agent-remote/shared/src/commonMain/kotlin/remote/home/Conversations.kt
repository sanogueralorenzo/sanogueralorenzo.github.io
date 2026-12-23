package remote.home

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.time.Clock
import kotlinx.coroutines.delay
import remote.*

private const val ProjectPreviewCount = 2
internal val RecentHeight = 48.dp
private val CommandStyle = TextStyle(fontSize = 13.sp, lineHeight = 18.sp, fontWeight = FontWeight.Medium)

@Composable
internal fun Recents(remote: Remote, modifier: Modifier) {
    val now by produceState(Clock.System.now().toEpochMilliseconds()) {
        while (true) {
            delay(30000)
            value = Clock.System.now().toEpochMilliseconds()
        }
    }
    LazyColumn(modifier) {
        items(remote.directory.latest, key = { it.key }) { session ->
            val minutes = (now - session.updated) / 60000
            val age = when {
                minutes < 1 -> "now"
                minutes < 60 -> "${minutes}m"
                minutes < 1440 -> "${minutes / 60}h"
                else -> "${minutes / 1440}d"
            }
            Shortcut(remote, session, age)
        }
    }
}

@Composable
internal fun Projects(remote: Remote, width: Dp, modifier: Modifier) {
    val measure = rememberTextMeasurer()
    val density = LocalDensity.current
    val columns = remember(remote.providers, width, measure, density) {
        with(density) {
            fun textWidth(text: String) = measure.measure(text, CommandStyle).size.width.toDp()
            val space = width - textWidth("New") - 42.dp
            val cell = (remote.providers.values.maxOfOrNull { textWidth(it) } ?: 0.dp) + 38.dp
            (space / cell).toInt().coerceAtLeast(1)
        }
    }
    var expanded by rememberSaveable { mutableStateOf(emptyList<String>()) }
    val directory = remote.directory
    LazyColumn(modifier) {
        if (directory.pinned.isNotEmpty()) {
            item { Box(Modifier.padding(8.dp)) { Eyebrow("Pinned", colors.primary) } }
            items(directory.pinned, key = { it.key }) { Shortcut(remote, it) }
        }
        for ((index, project) in directory.projects.withIndex()) {
            val open = project.id in expanded
            item(key = project.id) {
                if (index > 0 || directory.pinned.isNotEmpty()) ProjectDivider()
                ProjectHeader(project, open) {
                    expanded = if (open) expanded - project.id else expanded + project.id
                }
                if (remote.providers.isNotEmpty()) NewConversation(remote, project, columns)
            }
            items(if (open) project.sessions else project.sessions.take(ProjectPreviewCount), key = { it.key }) { Shortcut(remote, it) }
        }
        directory.other?.let { session ->
            item(key = session.key) {
                if (directory.projects.isNotEmpty() || directory.pinned.isNotEmpty()) ProjectDivider()
                Box(Modifier.padding(8.dp)) { Eyebrow("Other") }
                Shortcut(remote, session)
            }
        }
    }
}

@Composable
private fun ProjectDivider() {
    HorizontalDivider(Modifier.padding(horizontal = 8.dp, vertical = 4.dp), color = colors.outlineVariant)
}

@Composable
private fun ProjectHeader(project: Project, expanded: Boolean, toggle: () -> Unit) {
    val hasMore = project.sessions.size > ProjectPreviewCount
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp)
        .then(if (hasMore) Modifier.clickable(onClickLabel = if (expanded) "Show fewer" else "Show all", onClick = toggle) else Modifier)
        .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(project.name, Modifier.weight(1f), fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
            lineHeight = 20.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
        if (hasMore) Glyph(if (expanded) Symbol.Collapse else Symbol.Expand, colors.onSurfaceVariant, 18)
    }
}

@Composable
private fun NewConversation(remote: Remote, project: Project, columns: Int) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp)) {
        Row(Modifier.heightIn(min = 48.dp).padding(end = 10.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(2.dp)) {
            Glyph(Symbol.Add, colors.onSurfaceVariant, 14)
            Text("New", style = CommandStyle, color = colors.onSurfaceVariant)
        }
        Column(Modifier.weight(1f)) {
            for (row in remote.providers.entries.chunked(columns)) {
                Box {
                    Box(Modifier.matchParentSize().padding(vertical = 7.dp).background(colors.surfaceVariant, RoundedCornerShape(12.dp)))
                    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        row.forEachIndexed { index, (provider, label) ->
                            if (index > 0) Spacer(Modifier.size(1.dp, 16.dp).background(colors.outlineVariant))
                            StartButton(remote, project, provider, label, Modifier.weight(1f))
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun StartButton(remote: Remote, project: Project, provider: String, label: String, modifier: Modifier) {
    val enabled = remote.canStart(provider)
    Row(modifier.heightIn(min = 48.dp).alpha(if (enabled) 1f else .45f)
        .clip(RoundedCornerShape(12.dp))
        .semantics { contentDescription = "New $label conversation in ${project.name}" }
        .clickable(enabled = enabled, role = Role.Button) { remote.startProject(project, provider) }
        .padding(horizontal = 5.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(5.dp, Alignment.CenterHorizontally)) {
        ProviderMark(provider)
        Text(label, Modifier.weight(1f, fill = false), style = CommandStyle)
    }
}

@Composable
private fun Shortcut(remote: Remote, session: Session, age: String? = null) {
    Row(Modifier.fillMaxWidth().heightIn(min = if (age == null) 44.dp else RecentHeight).clip(RoundedCornerShape(12.dp))
        .semantics {
            contentDescription = session.provider.displayName() + ", " + session.title
            if (session.waiting) stateDescription = "Needs input"
            else if (session.busy) stateDescription = "Working"
        }
        .clickable(enabled = remote.canOpenRecent) { remote.openRecent(session) }
        .padding(horizontal = 8.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(3.dp)) {
            ProviderMark(session.provider)
            when (val instance = session.provider.substringAfter('-', "")) {
                "" -> Unit
                "work" -> Glyph(Symbol.Work, colors.onSurfaceVariant, 14)
                else -> Text(instance, fontSize = 12.sp, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
        Text(session.title, Modifier.weight(1f), fontSize = 15.sp, lineHeight = 20.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        when {
            session.waiting -> Box(Modifier.size(16.dp).background(colors.primary, CircleShape),
                contentAlignment = Alignment.Center) {
                Text("?", fontSize = 12.sp, lineHeight = 14.sp, fontWeight = FontWeight.Bold, color = colors.surface)
            }
            session.busy -> Box(Modifier.size(16.dp)) {
                if (remote.expanded == (age == null)) {
                    CircularProgressIndicator(Modifier.fillMaxSize(), strokeWidth = 2.dp, color = colors.secondary)
                }
            }
        }
        if (age != null) Text(age, fontSize = 12.sp, color = colors.onSurfaceVariant)
    }
}
