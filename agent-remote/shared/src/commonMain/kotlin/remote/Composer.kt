package remote

import androidx.compose.animation.animateContentSize
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.key.*
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun Composer(remote: Remote) {
    val recording = remote.mic != Mic.Off
    val hasText = remote.draft.isNotBlank()
    val expanded = recording || remote.writing || hasText
    val shape = RoundedCornerShape(30.dp)
    Column(Modifier.widthIn(max = 640.dp).fillMaxWidth().padding(horizontal = 16.dp, vertical = 14.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        remote.shared?.let { content ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f, fill = false)) {
                    Message(content.name) {
                        Text(it, maxLines = 2, overflow = TextOverflow.Ellipsis, fontSize = 15.sp, color = colors.onSurfaceVariant)
                    }
                }
                Action(Symbol.Close, !remote.pending) { remote.removeShared() }
            }
        }
        remote.editor.link?.let { url ->
            LinkRow(url) { if (!remote.pending) remote.editor.link = null }
        }
        if (recording && remote.editor.input.text.isNotBlank()) {
            Text(remote.editor.input.text.toString(), Modifier.padding(horizontal = 16.dp),
                maxLines = 2, overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant)
        }
        Row(Modifier.clip(shape).background(colors.surfaceVariant).border(1.dp, colors.outlineVariant, shape)
            .animateContentSize(alignment = Alignment.Center).padding(6.dp),
            verticalAlignment = Alignment.Bottom) {
            when {
                !expanded -> {
                    Mode(Symbol.Mic, remote.canRecord, remote::listen)
                    Spacer(Modifier.align(Alignment.CenterVertically).size(1.dp, 22.dp).background(colors.outlineVariant))
                    Mode(Symbol.Keyboard, !remote.pending, remote::write)
                }
                recording -> {
                    Action(Symbol.Close) { remote.cancelVoice() }
                    Box(Modifier.weight(1f).height(48.dp), contentAlignment = Alignment.Center) {
                        RecordingBar(remote)
                    }
                    Action(Symbol.Keyboard, remote.mic != Mic.Transcribing,
                        label = if (hasText) "Add speech to draft" else "Switch to typing") { remote.write() }
                }
                else -> {
                    Writing(remote, Modifier.weight(1f).padding(start = 14.dp))
                    Action(Symbol.Mic, remote.canRecord) { remote.listen() }
                    if (!hasText) Action(Symbol.Close) { remote.collapse() }
                }
            }
            if (recording || hasText) Submit(remote)
        }
    }
}

@Composable
private fun Mode(icon: Symbol, enabled: Boolean, click: () -> Unit) {
    Box(Modifier.size(66.dp, 48.dp).clip(CircleShape).semantics { contentDescription = icon.label }
        .clickable(enabled = enabled, role = Role.Button, onClick = click), contentAlignment = Alignment.Center) {
        Glyph(icon, colors.onSurface.copy(if (enabled) 1f else .32f), 25)
    }
}

@Composable
private fun Submit(remote: Remote) {
    val recording = remote.mic != Mic.Off
    val ready = if (recording) remote.mic == Mic.On && remote.canSend else remote.canSubmit
    val active = remote.activeTurn != null
    fun submit(queue: Boolean) {
        if (recording) remote.finish(queue) else remote.send(queue)
    }
    if (active) {
        Box(Modifier.heightIn(min = 48.dp).clip(CircleShape).clickable(enabled = ready, role = Role.Button) { submit(true) }
            .padding(horizontal = 10.dp), contentAlignment = Alignment.Center) {
            Text("Queue", color = colors.onSurface.copy(if (ready) 1f else .4f), fontSize = 14.sp, fontWeight = FontWeight.Medium)
        }
    }
    Box(Modifier.defaultMinSize(48.dp, 48.dp).clip(CircleShape).background(colors.onSurface.copy(if (ready) 1f else .25f))
        .semantics { if (!active) contentDescription = Symbol.Send.label }
        .clickable(enabled = ready, role = Role.Button) { submit(false) }, contentAlignment = Alignment.Center) {
        if (active) Text("Steer", Modifier.padding(horizontal = 14.dp), color = colors.surface, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
        else Glyph(Symbol.Send, colors.surface, 24)
    }
}

@Composable
private fun Writing(remote: Remote, modifier: Modifier) {
    val focus = remember { FocusRequester() }
    val editor = remote.editor
    val field = editor.input
    LaunchedEffect(editor) { editor.detectPaste() }
    val hint = if (remote.screen == Screen.Home) "Message…" else "Follow up…"
    BasicTextField(state = field, enabled = !remote.pending, modifier = modifier.heightIn(min = 48.dp)
        .focusRequester(focus).semantics { contentDescription = hint }.onPreviewKeyEvent {
            if (it.type == KeyEventType.KeyDown && it.key == Key.Enter && (it.isCtrlPressed || it.isMetaPressed)) {
                remote.send(queue = remote.activeTurn != null && it.isShiftPressed)
                true
            } else if (it.type == KeyEventType.KeyDown && it.key == Key.Escape && remote.draft.isBlank()) {
                remote.collapse()
                true
            } else false
        }, textStyle = TextStyle(color = colors.onSurface, fontSize = 17.sp, lineHeight = 24.sp),
        lineLimits = TextFieldLineLimits.MultiLine(maxHeightInLines = 5), cursorBrush = SolidColor(colors.primary),
        decorator = { inner ->
            Box(Modifier.padding(vertical = 12.dp), contentAlignment = Alignment.CenterStart) {
                if (field.text.isEmpty()) Text(hint, color = colors.onSurfaceVariant, fontSize = 17.sp, maxLines = 1)
                inner()
            }
        })
    LaunchedEffect(editor) { focus.requestFocus() }
}
