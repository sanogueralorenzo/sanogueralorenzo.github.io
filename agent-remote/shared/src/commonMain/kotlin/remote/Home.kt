package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.launch

@Composable
fun Home(remote: Remote) {
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 680.dp).fillMaxWidth().padding(start = 24.dp, top = 8.dp, end = 12.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Brand(25)
            Spacer(Modifier.weight(1f))
            Action(Symbol.Settings) { remote.settings() }
        }
        Column(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState(), reverseScrolling = true),
            horizontalAlignment = Alignment.CenterHorizontally) {
            Box(Modifier.weight(1f).fillMaxWidth().padding(24.dp), contentAlignment = Alignment.Center) {
                when {
                    !remote.connected -> Unit
                    remote.targetProvider !in remote.providers -> Text("${remote.targetProvider.displayName()} unavailable")
                    else -> Voice(remote)
                }
            }
            if (remote.recent.isNotEmpty() && remote.shared == null && remote.draft.isBlank() && remote.mic != Mic.Appending) {
                Recent(remote)
            }
        }
        Composer(remote)
    }
}

@Composable
private fun Recent(remote: Remote) {
    val pages = remember(remote.recent) { remote.recent.chunked(4) }
    val pager = rememberPagerState { pages.size }
    val scope = rememberCoroutineScope()
    Column(Modifier.widthIn(max = 640.dp).fillMaxWidth().padding(horizontal = 16.dp)) {
        Row(Modifier.fillMaxWidth().height(48.dp).padding(start = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Eyebrow("Recent")
            Spacer(Modifier.weight(1f))
            if (pager.pageCount > 1) {
                Action(Symbol.Newer, pager.canScrollBackward) {
                    scope.launch { pager.animateScrollToPage(pager.currentPage - 1) }
                }
                Action(Symbol.Older, pager.canScrollForward) {
                    scope.launch { pager.animateScrollToPage(pager.currentPage + 1) }
                }
            }
        }
        HorizontalPager(pager, pageSpacing = 12.dp, verticalAlignment = Alignment.Top) { page ->
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                for (row in pages[page].chunked(2)) {
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        for (session in row) Shortcut(session, remote.connected) { remote.openRecent(session) }
                        if (row.size == 1) Spacer(Modifier.weight(1f))
                    }
                }
            }
        }
    }
}

@Composable
private fun RowScope.Shortcut(session: Session, enabled: Boolean, open: () -> Unit) {
    val height = with(LocalDensity.current) { 36.sp.toDp() } + 18.dp
    Row(Modifier.weight(1f).heightIn(min = height).clip(RoundedCornerShape(16.dp)).background(colors.surfaceVariant)
        .semantics {
            contentDescription = session.provider.displayName() + ", " + session.title
            if (session.waiting) stateDescription = "Needs input"
            else if (session.busy) stateDescription = "Working"
        }
        .clickable(enabled = enabled, onClick = open).padding(horizontal = 12.dp, vertical = 9.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(9.dp)) {
        when {
            session.waiting -> Box(Modifier.size(16.dp).background(colors.primary, CircleShape),
                contentAlignment = Alignment.Center) {
                Text("?", fontSize = 12.sp, lineHeight = 14.sp, fontWeight = FontWeight.Bold, color = colors.surface)
            }
            session.busy -> CircularProgressIndicator(Modifier.size(16.dp), strokeWidth = 2.dp, color = colors.secondary)
            session.provider.substringBefore('-') == "claude" -> Glyph(Symbol.Claude, colors.primary, 16)
            else -> Glyph(Symbol.Terminal, colors.onSurfaceVariant, 16)
        }
        Text(session.title, fontSize = 14.sp, lineHeight = 18.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
}
