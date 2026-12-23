package remote.home

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.time.Duration.Companion.hours
import remote.*

internal val RecentHeight = 48.dp

@Composable
internal fun Conversations(remote: Remote, now: Long, expanded: Boolean, modifier: Modifier) {
    val directory = remote.directory
    val recent = if (expanded) directory.recent.takeWhile { now - it.updated < 24.hours.inWholeMilliseconds }
        else directory.latest
    LazyColumn(modifier, userScrollEnabled = expanded) {
        if (expanded && directory.pinned.isNotEmpty()) {
            item { Box(Modifier.padding(8.dp)) { Eyebrow("Pinned", colors.primary) } }
            items(directory.pinned, key = { it.key }) { Shortcut(remote, it, now, expanded) }
        }
        if (expanded && recent.isNotEmpty()) {
            item { Box(Modifier.padding(8.dp)) { Eyebrow("Recent") } }
        }
        items(recent, key = { it.key }) { Shortcut(remote, it, now, expanded) }
        if (expanded && recent.isEmpty() && directory.pinned.isEmpty()) {
            item {
                Text("No conversations in the last 24 hours", Modifier.padding(8.dp),
                    color = colors.onSurfaceVariant, fontSize = 14.sp)
            }
        }
    }
}

private fun age(minutes: Long) = when {
    minutes < 1 -> "now"
    minutes < 60 -> "${minutes}m"
    minutes < 1440 -> "${minutes / 60}h"
    else -> "${minutes / 1440}d"
}

@Composable
private fun Shortcut(remote: Remote, session: Session, now: Long, expanded: Boolean) {
    Row(Modifier.fillMaxWidth().heightIn(min = RecentHeight).clip(RoundedCornerShape(12.dp))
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
        Column(Modifier.weight(1f)) {
            Text(session.title, fontSize = 15.sp, lineHeight = 20.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (expanded && session.project.isNotBlank()) {
                Text(session.project, fontSize = 12.sp, lineHeight = 17.sp, color = colors.onSurfaceVariant,
                    maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
        when {
            session.waiting -> Box(Modifier.size(16.dp).background(colors.primary, CircleShape),
                contentAlignment = Alignment.Center) {
                Text("?", fontSize = 12.sp, lineHeight = 14.sp, fontWeight = FontWeight.Bold, color = colors.surface)
            }
            session.busy -> Box(Modifier.size(16.dp)) {
                if (remote.expanded == expanded) {
                    CircularProgressIndicator(Modifier.fillMaxSize(), strokeWidth = 2.dp, color = colors.secondary)
                }
            }
        }
        Text(age((now - session.updated) / 60000), fontSize = 12.sp, color = colors.onSurfaceVariant)
    }
}
