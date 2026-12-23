package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.key.*
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun Composer(remote: Remote) {
    val recording = remote.mic != Mic.Off
    val hasText = remote.draft.isNotBlank()
    val active = remote.activeTurn != null
    val writing = remote.writing
    val adding = recording && hasText
    val ready = if (recording) remote.mic == Mic.On else hasText && remote.canSubmit
    fun submit(queue: Boolean = false) {
        if (recording) remote.finish(queue) else remote.send(queue)
    }
    Column(Modifier.widthIn(max = 600.dp).fillMaxWidth().padding(horizontal = 16.dp, vertical = 18.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(14.dp)) {
        if (writing || adding) remote.editor.link?.let { url ->
            LinkRow(url) { remote.editor.link = null }
        }
        remote.shared?.let { content ->
            Row(Modifier.padding(start = 14.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f, fill = false)) {
                    Message(content.name) {
                        Text(it, maxLines = 2, overflow = TextOverflow.Ellipsis, fontSize = 15.sp, color = colors.onSurfaceVariant)
                    }
                }
                Action(Symbol.Close, !remote.pending) { remote.removeShared() }
            }
        }
        if (recording && remote.screen == Screen.Turn) Voice(remote, compact = true)
        when {
            writing && remote.screen == Screen.Turn -> Writing(remote)
            adding -> if (remote.editor.input.text.isNotBlank()) Text(remote.editor.input.text.toString(), maxLines = 2, overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant)
            hasText && !writing -> Column(Modifier.heightIn(max = 138.dp).verticalScroll(rememberScrollState())) {
                Message(remote.draft) { Text(it, fontSize = 17.sp, lineHeight = 24.sp) }
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
            when {
                recording -> Action(Symbol.Close) { remote.cancelVoice() }
                hasText && !writing -> Action(Symbol.Close, !remote.pending) { remote.draft = "" }
            }
            when {
                adding -> Primary("Add to draft", Symbol.Keyboard, ready) { remote.write() }
                recording && !ready -> Unit
                !recording && !hasText && !writing -> Primary("Speak", Symbol.Mic, remote.canRecord) { remote.listen() }
                active -> {
                    Pill("Queue", enabled = ready) { submit(queue = true) }
                    Primary("Steer", null, ready) { submit() }
                }
                else -> Primary("Send", Symbol.Send, ready) { submit() }
            }
            if (writing) Action(Symbol.Mic, remote.canRecord) { remote.listen() }
            else if (!adding) Action(Symbol.Keyboard, !remote.pending) { remote.write() }
        }
    }
}

@Composable
private fun Primary(label: String, icon: Symbol?, enabled: Boolean, click: () -> Unit) {
    val ink = colors.surface
    Row(Modifier.heightIn(min = 56.dp).clip(CircleShape).background(colors.onSurface.copy(if (enabled) 1f else .3f))
        .clickable(enabled = enabled, onClick = click).padding(horizontal = if (icon == null) 20.dp else 29.dp, vertical = 14.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Text(label, color = ink, fontWeight = FontWeight.SemiBold, fontSize = 17.sp)
        if (icon != null) Glyph(icon, ink, 20)
    }
}

@Composable
fun Writing(remote: Remote, home: Boolean = false) {
    val focus = remember { FocusRequester() }
    val editor = remote.editor
    val field = editor.input
    LaunchedEffect(editor) { editor.detectPaste() }
    val hint = if (home) "What’s next?" else "Follow up…"
    val style = if (home) TextStyle(fontFamily = serif, fontSize = 30.sp, lineHeight = 38.sp, textAlign = TextAlign.Center)
        else TextStyle(fontSize = 19.sp, lineHeight = 27.sp)
    BasicTextField(state = field, enabled = !remote.pending, modifier = Modifier.widthIn(max = 600.dp).fillMaxWidth().padding(horizontal = 12.dp)
        .focusRequester(focus).semantics { contentDescription = hint }.onPreviewKeyEvent {
            if (it.type == KeyEventType.KeyDown && it.key == Key.Enter && (it.isCtrlPressed || it.isMetaPressed)) {
                remote.send(queue = remote.activeTurn != null && it.isShiftPressed)
                true
            } else false
        }, textStyle = style.copy(color = colors.onSurface),
        lineLimits = TextFieldLineLimits.MultiLine(maxHeightInLines = 5), cursorBrush = SolidColor(colors.primary),
        decorator = { inner ->
            Box(Modifier.padding(vertical = 10.dp)) {
                if (field.text.isEmpty()) Text(hint, Modifier.fillMaxWidth(), style = style, color = colors.onSurfaceVariant)
                inner()
            }
        })
    LaunchedEffect(remote.key) { focus.requestFocus() }
}
