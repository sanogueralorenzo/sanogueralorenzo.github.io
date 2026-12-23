package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

private const val PreviewCount = 2

@Composable
fun Home(remote: Remote) {
    val directory = remote.directory
    val (projects, others) = remember(directory) { directory.projects.partition { it.configured } }
    var more by remember { mutableStateOf(false) }
    val expanded = remember { mutableStateListOf<String>() }
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 640.dp).fillMaxWidth().padding(start = 24.dp, top = 4.dp, end = 12.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Brand(24)
            Spacer(Modifier.weight(1f))
            Action(Symbol.Settings) { remote.settings() }
        }
        LazyColumn(Modifier.weight(1f).widthIn(max = 640.dp).fillMaxWidth().padding(horizontal = 16.dp),
            verticalArrangement = Arrangement.Bottom) {
            if (directory.pinned.isNotEmpty()) {
                item { Box(Modifier.padding(8.dp)) { Eyebrow("Pinned", colors.primary) } }
                items(directory.pinned, key = { it.key }) { Shortcut(remote, it) }
            }
            fun LazyListScope.project(project: Project) {
                val open = project.id in expanded
                item(key = project.id) {
                    ProjectHeader(remote, project, open) {
                        if (open) expanded.remove(project.id) else expanded.add(project.id)
                    }
                }
                items(if (open) project.sessions else project.sessions.take(PreviewCount), key = { it.key }) { Shortcut(remote, it) }
            }
            projects.forEach { project(it) }
            if (others.isNotEmpty()) item {
                Row(Modifier.fillMaxWidth().height(48.dp).clickable { more = !more }.padding(horizontal = 8.dp),
                    verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text(if (more) "Fewer folders" else "More folders", color = colors.onSurfaceVariant, fontSize = 14.sp)
                    Glyph(if (more) Symbol.Collapse else Symbol.Expand, colors.onSurfaceVariant, 16)
                }
            }
            if (more) others.forEach { project(it) }
        }
        remote.destination?.let { target ->
            Row(Modifier.widthIn(max = 640.dp).fillMaxWidth().padding(start = 24.dp, end = 16.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Text("New · " + target.provider.displayName() + " · " + target.name, Modifier.weight(1f),
                    fontSize = 14.sp, fontWeight = FontWeight.Medium, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Action(Symbol.Close, remote.mic == Mic.Off, "Use automatic routing") { remote.home() }
            }
        }
        if (remote.connected && remote.targetProvider !in remote.providers) {
            Text("${remote.targetProvider.displayName()} unavailable", color = colors.onSurfaceVariant)
        }
        Composer(remote)
    }
}

@Composable
private fun ProjectHeader(remote: Remote, project: Project, expanded: Boolean, toggle: () -> Unit) {
    HorizontalDivider(Modifier.padding(horizontal = 8.dp, vertical = 4.dp), color = colors.outlineVariant)
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val actionsWidth = (maxWidth - 132.dp).coerceAtLeast(64.dp)
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            val hasMore = project.sessions.size > PreviewCount
            Row(Modifier.weight(1f).heightIn(min = 48.dp)
                .then(if (hasMore) Modifier.clickable(onClickLabel = if (expanded) "Show fewer" else "Show all", onClick = toggle) else Modifier)
                .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                Text(project.name.replace(".", "\u200B."), Modifier.weight(1f, fill = false),
                    fontSize = 15.sp, fontWeight = FontWeight.SemiBold, lineHeight = 18.sp,
                    maxLines = 2, overflow = TextOverflow.Ellipsis)
                if (hasMore) Glyph(if (expanded) Symbol.Collapse else Symbol.Expand, colors.onSurfaceVariant, 15)
            }
            FlowRow(Modifier.widthIn(max = actionsWidth), horizontalArrangement = Arrangement.End) {
                for (provider in remote.providers) {
                    StartButton(remote, project, provider)
                }
            }
        }
    }
}

@Composable
private fun StartButton(remote: Remote, project: Project, provider: String) {
    val compact = remote.providers.size > 3
    val enabled = remote.canSubmit && (remote.shared == null || provider.startsWith("codex"))
    Box(Modifier.height(48.dp).alpha(if (enabled) 1f else .45f).clip(CircleShape)
        .semantics { contentDescription = "New ${provider.displayName()} conversation in ${project.name}" }
        .clickable(enabled = enabled, role = Role.Button) { remote.startProject(project, provider) }
        .padding(horizontal = 2.dp), contentAlignment = Alignment.Center) {
        Row(Modifier.height(32.dp).background(colors.surfaceVariant, CircleShape)
            .padding(horizontal = if (compact) 4.dp else 6.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(2.dp)) {
            Glyph(Symbol.Add, colors.onSurfaceVariant, 10)
            ProviderIcon(provider)
        }
    }
}

@Composable
private fun ProviderIcon(provider: String) {
    if (provider.startsWith("claude")) Glyph(Symbol.Claude, colors.primary, 17)
    else Glyph(Symbol.Terminal, colors.onSurface, 17)
    when (val instance = provider.substringAfter('-', "")) {
        "" -> Unit
        "work" -> Glyph(Symbol.Work, colors.onSurfaceVariant, 14)
        else -> Text(instance, fontSize = 12.sp, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
private fun Shortcut(remote: Remote, session: Session) {
    Row(Modifier.fillMaxWidth().heightIn(min = 44.dp).clip(RoundedCornerShape(12.dp))
        .semantics {
            contentDescription = session.provider.displayName() + ", " + session.title
            if (session.waiting) stateDescription = "Needs input"
            else if (session.busy) stateDescription = "Working"
        }
        .clickable(enabled = remote.canSubmit && remote.shared == null) { remote.openRecent(session) }
        .padding(horizontal = 8.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(3.dp)) {
            ProviderIcon(session.provider)
        }
        Text(session.title, Modifier.weight(1f), fontSize = 15.sp, lineHeight = 20.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        when {
            session.waiting -> Box(Modifier.size(16.dp).background(colors.primary, CircleShape),
                contentAlignment = Alignment.Center) {
                Text("?", fontSize = 12.sp, lineHeight = 14.sp, fontWeight = FontWeight.Bold, color = colors.surface)
            }
            session.busy -> CircularProgressIndicator(Modifier.size(16.dp), strokeWidth = 2.dp, color = colors.secondary)
        }
    }
}
