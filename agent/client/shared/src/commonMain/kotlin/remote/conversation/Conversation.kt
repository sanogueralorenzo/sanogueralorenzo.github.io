package remote.conversation

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*
import remote.composer.Composer

@Composable
fun Conversation(remote: Remote, wide: Boolean) {
    val feed = remote.items
    val active = feed.filter { it.active }
    val list = rememberLazyListState()
    val newest = feed.asReversed()
    LaunchedEffect(remote.jump, feed.size) {
        val index = newest.indexOfFirst { it.id == remote.jump }
        if (index >= 0) {
            list.scrollToItem(index)
            remote.jump = ""
        }
    }
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 680.dp).fillMaxWidth().padding(start = 22.dp, end = 8.dp, top = 6.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Brand(28)
            Text("Agent", Modifier.weight(1f), fontFamily = serif, fontSize = 25.sp)
            if (active.isNotEmpty()) {
                TextButton(onClick = {
                    val current = newest.getOrNull(list.firstVisibleItemIndex)
                    remote.jump = active[(active.indexOf(current) + 1) % active.size].id
                }) { Text("${active.size} active") }
            }
            Action(Symbol.Settings) { remote.settings() }
        }
        Box(Modifier.weight(1f).widthIn(max = 680.dp).fillMaxWidth(), contentAlignment = Alignment.Center) {
            if (feed.isEmpty()) {
                if (remote.loading) Loading(Modifier) else Column(Modifier.padding(28.dp),
                    horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(20.dp)) {
                    Heading("What can I do for you?", wide)
                }
            } else {
                LazyColumn(Modifier.fillMaxSize(), state = list, reverseLayout = true,
                    contentPadding = PaddingValues(horizontal = 22.dp, vertical = 16.dp),
                    verticalArrangement = Arrangement.spacedBy(24.dp, Alignment.Bottom)) {
                    items(newest, key = { it.id }) { item -> ExchangeRow(remote, item, wide) }
                }
                if (list.firstVisibleItemIndex > 0) Box(Modifier.align(Alignment.BottomCenter)) {
                    Pill("Latest ↓") { remote.jump = feed.last().id }
                }
            }
        }
        Composer(remote)
    }
}

@Composable
private fun ExchangeRow(remote: Remote, item: Exchange, wide: Boolean) {
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Column(Modifier.align(if (item.status == "approval") Alignment.Start else Alignment.End).widthIn(max = if (wide) 510.dp else 310.dp)
            .background(colors.surfaceVariant, RoundedCornerShape(21.dp)).padding(horizontal = 17.dp, vertical = 12.dp),
            verticalArrangement = Arrangement.spacedBy(5.dp)) {
            if (item.origin.isNotBlank()) Eyebrow(item.origin)
            if (item.goal) Eyebrow("Goal", colors.primary)
            if (item.quote.isNotBlank()) Text("↳ " + item.quote, maxLines = 2, overflow = TextOverflow.Ellipsis,
                color = colors.onSurfaceVariant, fontSize = 14.sp)
            if (item.file.isNotBlank()) Text(item.file, color = colors.primary, fontWeight = FontWeight.Medium)
            SelectionContainer {
                Message(item.text) { Text(it, fontSize = 17.sp, lineHeight = 24.sp) }
            }
        }
        if (item.answer.isNotBlank()) SelectionContainer {
            if (item.status == "failed") Text(item.answer, color = colors.error)
            else Answer(item.answer, item.active, wide)
        }
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            val label = when (item.status) {
                "routing" -> "Planning…"
                "queued" -> item.waiting.ifBlank { "Queued" }
                "working" -> "Working…"
                "cancelled" -> "Cancelled"
                "interrupted" -> "Stopped"
                else -> ""
            }
            if (label.isNotEmpty()) Text(label, Modifier.weight(1f), maxLines = 2, overflow = TextOverflow.Ellipsis,
                color = colors.onSurfaceVariant, fontSize = 14.sp)
            fun control(name: String) = remote.control(name, item)
            if (item.status == "approval") {
                Pill("Allow", active = true, enabled = remote.canSubmit) { control("allow") }
                Spacer(Modifier.width(10.dp))
                Pill("Decline", enabled = remote.canSubmit) { control("decline") }
            } else if (item.active) {
                if (item.status == "queued") Action(Symbol.Close, remote.canSubmit, "Remove queued request") { control("remove") }
                if (item.status != "routing") TextButton(enabled = remote.canSubmit, onClick = { remote.target = item }) { Text("Steer") }
                TextButton(enabled = remote.canSubmit, onClick = { control("stop") }) { Text("Stop") }
            } else {
                if (item.status == "interrupted") TextButton(enabled = remote.canSubmit, onClick = { control("resume") }) { Text("Continue") }
                if (item.status == "failed") TextButton(enabled = remote.canSubmit, onClick = { control("retry") }) { Text("Retry") }
                if (item.status == "ready") {
                    TextButton(enabled = remote.canSubmit, onClick = { remote.target = item }) { Text("Reply") }
                    if (item == remote.items.lastOrNull() && remote.editor.empty) {
                        TextButton(enabled = remote.canSubmit, onClick = { control("suggest") }) { Text("Suggest reply") }
                    }
                }
            }
        }
    }
}
