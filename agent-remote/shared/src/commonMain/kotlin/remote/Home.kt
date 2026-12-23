package remote

import androidx.compose.animation.Crossfade
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.AnchoredDraggableDefaults
import androidx.compose.foundation.gestures.AnchoredDraggableState
import androidx.compose.foundation.gestures.DraggableAnchors
import androidx.compose.foundation.gestures.Orientation
import androidx.compose.foundation.gestures.anchoredDraggable
import androidx.compose.foundation.gestures.animateTo
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.launch
import kotlin.math.roundToInt
import kotlin.time.Clock
import org.jetbrains.compose.resources.painterResource
import remote.resources.Res
import remote.resources.chatgpt

private const val ProjectPreviewCount = 2
private val HandleHeight = 48.dp
private val RecentHeight = 48.dp

@Composable
fun Home(remote: Remote) {
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 640.dp).fillMaxWidth().padding(start = 24.dp, top = 4.dp, end = 12.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Brand(24)
            Spacer(Modifier.weight(1f))
            Action(Symbol.Settings) { remote.settings() }
        }
        ConversationSheet(remote, Modifier.weight(1f).widthIn(max = 640.dp).fillMaxWidth().padding(horizontal = 16.dp))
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
private fun ConversationSheet(remote: Remote, modifier: Modifier) {
    val directory = remote.directory
    val expandedProjects = remember { mutableStateListOf<String>() }
    val scope = rememberCoroutineScope()
    BoxWithConstraints(modifier.clipToBounds()) {
        if (directory.latest.isEmpty() && directory.projects.isEmpty()) return@BoxWithConstraints
        val density = LocalDensity.current
        val row = with(density) { maxOf(RecentHeight, 20.sp.toDp() + 16.dp) }
        val travel = with(density) { (maxHeight - HandleHeight - row * directory.latest.size).toPx().coerceAtLeast(1f) }
        val sheet = remember(travel) {
            AnchoredDraggableState(remote.expanded, DraggableAnchors { true at 0f; false at travel })
        }
        val threshold = with(density) { 56.dp.toPx() }
        val fling = AnchoredDraggableDefaults.flingBehavior(sheet, positionalThreshold = { minOf(it / 2, threshold) })
        LaunchedEffect(sheet, remote.expanded) {
            if (sheet.settledValue != remote.expanded) sheet.animateTo(remote.expanded)
        }
        LaunchedEffect(sheet) {
            snapshotFlow { sheet.settledValue }.drop(1).collect { remote.showProjects(it) }
        }
        Column(Modifier.fillMaxSize().offset { IntOffset(0, sheet.requireOffset().roundToInt()) }
            .anchoredDraggable(sheet, Orientation.Vertical, flingBehavior = fling)) {
            val open = sheet.currentValue
            SheetHandle(open) { scope.launch { sheet.animateTo(!sheet.targetValue) } }
            Crossfade(open, animationSpec = tween(140)) { full ->
                if (full) Projects(remote, expandedProjects)
                else Recents(remote)
            }
        }
    }
}

@Composable
private fun SheetHandle(open: Boolean, toggle: () -> Unit) {
    Row(Modifier.fillMaxWidth().height(HandleHeight).clip(CircleShape)
        .semantics { contentDescription = if (open) "Show recent conversations" else "Show all projects" }
        .clickable(role = Role.Button, onClick = toggle)
        .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        HorizontalDivider(Modifier.weight(1f), color = colors.outlineVariant)
        Box(Modifier.size(48.dp, 24.dp).background(colors.surfaceVariant, CircleShape),
            contentAlignment = Alignment.Center) {
            Glyph(if (open) Symbol.Expand else Symbol.Collapse, colors.onSurfaceVariant, 18)
        }
        HorizontalDivider(Modifier.weight(1f), color = colors.outlineVariant)
    }
}

@Composable
private fun Recents(remote: Remote) {
    val now by produceState(Clock.System.now().toEpochMilliseconds()) {
        while (true) {
            delay(30000)
            value = Clock.System.now().toEpochMilliseconds()
        }
    }
    LazyColumn {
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
private fun Projects(remote: Remote, expanded: MutableList<String>) {
    val directory = remote.directory
    LazyColumn {
        if (directory.pinned.isNotEmpty()) {
            item { Box(Modifier.padding(8.dp)) { Eyebrow("Pinned", colors.primary) } }
            items(directory.pinned, key = { it.key }) { Shortcut(remote, it) }
        }
        for ((index, project) in directory.projects.withIndex()) {
            val open = project.id in expanded
            item(key = project.id) {
                if (index > 0 || directory.pinned.isNotEmpty()) ProjectDivider()
                ProjectHeader(remote, project, open) {
                    if (open) expanded.remove(project.id) else expanded.add(project.id)
                }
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
private fun ProjectHeader(remote: Remote, project: Project, expanded: Boolean, toggle: () -> Unit) {
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val actionsWidth = (maxWidth - 132.dp).coerceAtLeast(64.dp)
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            val hasMore = project.sessions.size > ProjectPreviewCount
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
    else Icon(painterResource(Res.drawable.chatgpt), contentDescription = null,
        modifier = Modifier.size(17.dp).requiredSize(34.dp), tint = colors.onSurface)
    when (val instance = provider.substringAfter('-', "")) {
        "" -> Unit
        "work" -> Glyph(Symbol.Work, colors.onSurfaceVariant, 14)
        else -> Text(instance, fontSize = 12.sp, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis)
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
        if (age != null) Text(age, fontSize = 12.sp, color = colors.onSurfaceVariant)
    }
}
