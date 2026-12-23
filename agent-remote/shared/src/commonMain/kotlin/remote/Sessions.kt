package remote

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.time.Clock

private fun age(updated: Long): String {
    val minutes = (Clock.System.now().toEpochMilliseconds() - updated).coerceAtLeast(0) / 60000
    return when {
        minutes == 0L -> "now"
        minutes < 60 -> "${minutes}m"
        minutes < 1440 -> "${minutes / 60}h"
        else -> "${minutes / 1440}d"
    }
}

@Composable
fun Sessions(remote: Remote, modifier: Modifier, wide: Boolean) {
    val search = remember { TextFieldState() }
    val query = search.text.toString()
    var searching by remember { mutableStateOf(false) }
    val sessions = remote.sessions.filter { s ->
        query.isBlank() || listOf(s.title, s.cwd, s.provider).any { it.contains(query.trim(), ignoreCase = true) }
    }
    Column(modifier.fillMaxHeight().background(if (wide) colors.surfaceVariant else colors.surface)) {
        Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 12.dp, top = 12.dp), verticalAlignment = Alignment.CenterVertically) {
            Glyph(Symbol.Brand, colors.primary, 25)
            Spacer(Modifier.width(10.dp))
            Text("Agent Remote", fontWeight = FontWeight.Bold, fontSize = 20.sp, letterSpacing = (-.7).sp, modifier = Modifier.weight(1f))
            Action(Symbol.New, enabled = remote.connected && remote.providers.isNotEmpty(), filled = true) { remote.navigate(Screen.New) }
        }
        Row(Modifier.fillMaxWidth().padding(start = 21.dp, top = 12.dp, end = 9.dp), verticalAlignment = Alignment.CenterVertically) {
            Eyebrow("Sessions")
            Spacer(Modifier.weight(1f))
            Action(if (searching) Symbol.Close else Symbol.Search) { searching = !searching; search.edit { replace(0, length, "") } }
            Action(Symbol.Refresh, enabled = !remote.loading) { remote.refresh() }
        }
        if (searching) Box(Modifier.padding(horizontal = 14.dp, vertical = 6.dp)) {
            Field(search, "Find a session or project")
        }
        if (remote.loading) LinearProgressIndicator(Modifier.fillMaxWidth().height(2.dp), color = colors.primary)
        LazyColumn(Modifier.weight(1f), contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)) {
            if (sessions.isEmpty()) item {
                Text(when {
                    !remote.connected -> "Waiting for the host…"
                    remote.providers.isEmpty() -> "Start the Codex daemon or sign in to Claude on your computer."
                    query.isNotBlank() -> "No matching sessions."
                    else -> "Start your first session with +."
                }, Modifier.padding(16.dp), color = colors.onSurfaceVariant)
            }
            items(sessions, key = { it.key }) { s ->
                val chosen = remote.key == s.key
                Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(13.dp))
                    .background(if (chosen) colors.secondaryContainer else Color.Transparent)
                    .clickable { remote.navigate(Screen.Turn, s) }.padding(horizontal = 12.dp, vertical = 14.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Text(s.title, Modifier.weight(1f), maxLines = 2, overflow = TextOverflow.Ellipsis,
                            fontSize = if (wide) 15.sp else 17.sp, lineHeight = if (wide) 20.sp else 23.sp,
                            fontWeight = FontWeight.SemiBold, letterSpacing = (-.3).sp)
                        Text(if (s.busy) "Working" else age(s.updated), color = if (s.busy) colors.primary else colors.onSurfaceVariant,
                            fontSize = 12.sp)
                    }
                    Spacer(Modifier.height(5.dp))
                    Text(s.provider.displayName() + "   ·   " + s.cwd.substringAfterLast('/'), fontSize = 13.sp,
                        color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                if (!wide) HorizontalDivider(Modifier.padding(horizontal = 12.dp), color = colors.outlineVariant)
            }
        }
        HorizontalDivider(color = colors.outlineVariant)
        Row(Modifier.fillMaxWidth().clickable { remote.navigate(Screen.Settings) }.padding(start = 21.dp, end = 20.dp, top = 16.dp, bottom = 16.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(9.dp)) {
            Box(Modifier.size(8.dp).background(if (remote.connected) colors.secondary else colors.onSurfaceVariant, CircleShape))
            Text(remote.computer.ifBlank { "Connection settings" }, Modifier.weight(1f), fontSize = 14.sp)
            Glyph(Symbol.Settings)
        }
    }
}

@Composable
fun NewSession(remote: Remote, wide: Boolean) {
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.fillMaxWidth().padding(8.dp), verticalAlignment = Alignment.CenterVertically) {
            Action(Symbol.Back) { remote.navigate(Screen.Sessions) }
            Text("New session", fontWeight = FontWeight.SemiBold)
        }
        HorizontalDivider(color = colors.outlineVariant)
        Column(Modifier.weight(1f).widthIn(max = 680.dp).fillMaxWidth().verticalScroll(rememberScrollState())
            .padding(if (wide) 40.dp else 22.dp), verticalArrangement = Arrangement.spacedBy(18.dp)) {
            if (remote.pending && remote.turn != null) {
                Heading(remote.turn!!.question)
                Text("Starting session…")
            } else {
                Heading("Where shall we start?", wide)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    remote.providers.forEach { name ->
                        Pill(name.displayName(), active = remote.provider == name) { remote.provider = name }
                    }
                }
                Eyebrow("Working folder")
                Field(remote.folder, "Absolute path on host")
                remote.sessions.map { it.cwd }.distinct().filter { it != remote.cwd }.take(4).forEach { path ->
                    Text(path.replacePrefix(remote.home, "~"), Modifier.fillMaxWidth().clickable { remote.cwd = path }.padding(vertical = 9.dp),
                        color = colors.onSurfaceVariant, fontSize = 14.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                }
            }
        }
        Composer(remote)
    }
}

private fun String.replacePrefix(prefix: String, replacement: String) =
    if (prefix.isNotEmpty() && startsWith(prefix)) replacement + removePrefix(prefix) else this
