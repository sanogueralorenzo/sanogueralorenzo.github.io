package remote.composer

import androidx.compose.animation.animateContentSize
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.material3.CircularProgressIndicator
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
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*

@Composable
fun Composer(remote: Remote) {
    val recording = remote.voice.recording
    val editor = remote.editor
    val hasText = editor.text.isNotBlank()
    val appending = remote.voice.state == Mic.Appending
    val transcribing = remote.voice.state == Mic.Transcribing
    val editable = !remote.pending && !appending && !transcribing
    val focus = remember { FocusRequester() }
    var focusAfterVoice by remember { mutableStateOf(false) }
    LaunchedEffect(remote.target) {
        if (remote.target != null) focus.requestFocus()
    }
    LaunchedEffect(remote.voice.state) {
        if (focusAfterVoice && remote.voice.state == Mic.Off) {
            focusAfterVoice = false
            focus.requestFocus()
        }
    }
    val inset = 5.dp
    val shape = RoundedCornerShape(29.dp)
    Column(Modifier.widthIn(max = 680.dp).fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        remote.target?.let { item ->
            Row(Modifier.fillMaxWidth().padding(start = 14.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Eyebrow(if (remote.steering) "Steer" else "Reply", colors.primary)
                    Text(item.answer.ifBlank { item.text }, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                Action(Symbol.Close, editable) { remote.target = null }
            }
        }
        editor.shared?.let { content ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f, fill = false)) {
                    Message(content.name) {
                        Text(it, maxLines = 2, overflow = TextOverflow.Ellipsis, fontSize = 15.sp, color = colors.onSurfaceVariant)
                    }
                }
                Action(Symbol.Close, editable) { editor.attach(null) }
            }
        }
        editor.link?.let { url ->
            LinkRow(url, enabled = editable) { editor.link = null }
        }
        if ((recording || transcribing) && editor.input.text.isNotBlank()) {
            Text(editor.input.text.toString(), Modifier.padding(horizontal = 16.dp),
                maxLines = 2, overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant)
        }
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.Bottom,
            horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Row(Modifier.weight(1f).clip(shape).background(colors.surfaceVariant).border(1.dp, colors.outlineVariant, shape)
                .animateContentSize(alignment = Alignment.BottomCenter).padding(inset),
                verticalAlignment = Alignment.Bottom) {
                if (transcribing) {
                    Action(Symbol.Close, label = "Cancel transcription") { remote.voice.cancel() }
                    Text("Transcribing…", Modifier.weight(1f).align(Alignment.CenterVertically),
                        color = colors.onSurfaceVariant, fontSize = 15.sp)
                    AudioProgress()
                } else if (recording) {
                    Action(Symbol.Close) { remote.voice.cancel() }
                    Box(Modifier.weight(1f).height(48.dp), contentAlignment = Alignment.Center) {
                        RecordingBar(remote.voice)
                    }
                    if (remote.voice.recordingClip) {
                        Action(Symbol.Stop, remote.voice.state == Mic.On, label = "Stop and attach audio") {
                            remote.voice.finishClip()
                        }
                    } else if (hasText) {
                        Action(Symbol.Stop, remote.voice.state == Mic.On, label = "Add speech to draft") {
                            focusAfterVoice = true
                            remote.finish(review = true)
                        }
                    } else {
                        Action(Symbol.Keyboard) {
                            focusAfterVoice = true
                            remote.voice.cancel()
                        }
                    }
                    if (!remote.voice.recordingClip) Submit(remote)
                } else {
                    BoxWithConstraints(Modifier.fillMaxWidth()) {
                        val stacked = hasText && maxWidth < 284.dp
                        val field = if (stacked) Modifier.padding(start = 16.dp, end = 16.dp, bottom = 48.dp)
                            else Modifier.padding(start = 48.dp, end = if (hasText) 96.dp else 48.dp)
                        Writing(remote, Modifier.fillMaxWidth().then(field).focusRequester(focus), editable)
                        Row(Modifier.align(Alignment.BottomCenter)) {
                            ComposerMenu(remote)
                            Spacer(Modifier.weight(1f))
                            if (appending) AudioProgress()
                            else Action(Symbol.Mic, remote.canRecord) { remote.voice.start() }
                            if (hasText) Submit(remote)
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun AudioProgress() {
    Box(Modifier.size(48.dp), contentAlignment = Alignment.Center) {
        CircularProgressIndicator(Modifier.size(21.dp).semantics { contentDescription = "Adding audio" },
            color = colors.primary, strokeWidth = 2.dp)
    }
}

@Composable
private fun Submit(remote: Remote) {
    val recording = remote.voice.recording
    val ready = if (recording) remote.voice.state == Mic.On && remote.canSend else remote.canSubmit
    ComposerAction(Symbol.Send, ready, "Send") {
        if (recording) remote.finish() else remote.send()
    }
}

@Composable
private fun ComposerAction(icon: Symbol, ready: Boolean, label: String, click: () -> Unit) {
    val stop = icon == Symbol.Stop
    val background = if (stop) colors.primary.copy(alpha = .09f) else colors.onSurface.copy(if (ready) 1f else .25f)
    val tint = if (stop) colors.primary.copy(alpha = if (ready) 1f else .4f) else colors.surface
    Box(Modifier.size(48.dp).clip(CircleShape).background(background)
        .semantics { contentDescription = label }
        .clickable(enabled = ready, role = Role.Button, onClick = click), contentAlignment = Alignment.Center) {
        Glyph(icon, tint, 24)
    }
}

@Composable
private fun Writing(remote: Remote, modifier: Modifier, enabled: Boolean) {
    val editor = remote.editor
    val field = editor.input
    LaunchedEffect(editor) { editor.detectPaste() }
    val hint = if (remote.steering) "Change direction…" else if (remote.target != null) "Reply…" else "Message Agent…"
    BasicTextField(state = field, enabled = enabled, modifier = modifier.heightIn(min = 48.dp)
        .semantics { contentDescription = hint }.onPreviewKeyEvent {
            if (it.type == KeyEventType.KeyDown && it.key == Key.Enter && (it.isCtrlPressed || it.isMetaPressed)) {
                remote.send()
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
}
