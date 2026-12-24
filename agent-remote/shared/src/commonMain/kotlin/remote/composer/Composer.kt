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
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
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
import remote.*

@Composable
fun Composer(remote: Remote) {
    val recording = remote.voice.recording
    val hasText = remote.editor.text.isNotBlank()
    val appending = remote.voice.state == Mic.Appending
    val editable = !remote.pending && !appending
    val focus = remember { FocusRequester() }
    var focusAfterVoice by remember(remote.key) { mutableStateOf(false) }
    LaunchedEffect(remote.destination) {
        if (remote.destination != null && !recording) focus.requestFocus()
    }
    LaunchedEffect(remote.voice.state) {
        if (focusAfterVoice && remote.voice.state == Mic.Off) {
            focusAfterVoice = false
            focus.requestFocus()
        }
    }
    val followUp = remote.screen == Screen.Turn
    val inset = if (followUp) 3.dp else 6.dp
    val shape = RoundedCornerShape(24.dp + inset)
    Column(Modifier.widthIn(max = if (followUp) 560.dp else 640.dp).fillMaxWidth()
        .padding(horizontal = if (followUp) 24.dp else 16.dp, vertical = 14.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        if (!followUp && remote.connected && remote.targetProvider !in remote.providers) {
            Text("${remote.targetProvider.displayName()} unavailable", color = colors.onSurfaceVariant)
        }
        remote.shared?.let { content ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f, fill = false)) {
                    Message(content.name) {
                        Text(it, maxLines = 2, overflow = TextOverflow.Ellipsis, fontSize = 15.sp, color = colors.onSurfaceVariant)
                    }
                }
                Action(Symbol.Close, editable) { remote.removeShared() }
            }
        }
        remote.editor.link?.let { url ->
            LinkRow(url, enabled = editable) { remote.editor.link = null }
        }
        if (recording && remote.editor.input.text.isNotBlank()) {
            Text(remote.editor.input.text.toString(), Modifier.padding(horizontal = 16.dp),
                maxLines = 2, overflow = TextOverflow.Ellipsis, color = colors.onSurfaceVariant)
        }
        val canStop = remote.turn?.canStop == true
        val drafting = recording || hasText
        Column(Modifier.clip(shape).background(colors.surfaceVariant).border(1.dp, colors.outlineVariant, shape)
            .animateContentSize(alignment = Alignment.BottomCenter).padding(inset)) {
            Row(verticalAlignment = Alignment.Bottom) {
                if (recording) {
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
                } else {
                    ComposerMenu(remote)
                    Writing(remote, Modifier.weight(1f).focusRequester(focus), editable)
                    if (appending) {
                        Box(Modifier.size(48.dp), contentAlignment = Alignment.Center) {
                            CircularProgressIndicator(Modifier.size(21.dp).semantics { contentDescription = "Adding audio" },
                                color = colors.primary, strokeWidth = 2.dp)
                        }
                    } else Action(Symbol.Mic, remote.canRecord) { remote.voice.start() }
                }
                if (canStop && !drafting) {
                    PrimaryAction(remote.connected, Symbol.Stop) { remote.command("stop") }
                } else if (!canStop && drafting && !remote.voice.recordingClip) Submit(remote)
            }
            if (canStop && drafting) {
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    TextButton(enabled = remote.connected, onClick = { remote.command("stop") }) {
                        Glyph(Symbol.Stop, LocalContentColor.current, 16)
                        Spacer(Modifier.width(5.dp))
                        Text(if (recording) "Stop task" else "Stop")
                    }
                    Spacer(Modifier.weight(1f))
                    if (!remote.voice.recordingClip) Submit(remote)
                }
            }
        }
    }
}

@Composable
private fun Submit(remote: Remote) {
    val recording = remote.voice.recording
    val ready = if (recording) remote.voice.state == Mic.On && remote.canSend else remote.canSubmit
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
    if (active) PrimaryAction(ready, text = "Steer") { submit(false) }
    else PrimaryAction(ready, Symbol.Send) { submit(false) }
}

@Composable
private fun PrimaryAction(ready: Boolean, icon: Symbol? = null, text: String = "", onClick: () -> Unit) {
    Box(Modifier.defaultMinSize(48.dp, 48.dp).clip(CircleShape).background(colors.onSurface.copy(if (ready) 1f else .25f))
        .semantics { if (icon != null) contentDescription = icon.label }
        .clickable(enabled = ready, role = Role.Button, onClick = onClick), contentAlignment = Alignment.Center) {
        if (icon != null) Glyph(icon, colors.surface, 24)
        else Text(text, Modifier.padding(horizontal = 14.dp), color = colors.surface, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
    }
}

@Composable
private fun Writing(remote: Remote, modifier: Modifier, enabled: Boolean) {
    val editor = remote.editor
    val field = editor.input
    LaunchedEffect(editor) { editor.detectPaste() }
    val home = remote.screen == Screen.Home
    BasicTextField(state = field, enabled = enabled, modifier = modifier.heightIn(min = 48.dp)
        .semantics { contentDescription = if (home) "Message" else "Follow up" }.onPreviewKeyEvent {
            if (it.type == KeyEventType.KeyDown && it.key == Key.Enter && (it.isCtrlPressed || it.isMetaPressed)) {
                remote.send(queue = remote.activeTurn != null && it.isShiftPressed)
                true
            } else false
        }, textStyle = TextStyle(color = colors.onSurface, fontSize = 17.sp, lineHeight = 24.sp),
        lineLimits = TextFieldLineLimits.MultiLine(maxHeightInLines = 5), cursorBrush = SolidColor(colors.primary),
        decorator = { inner ->
            Box(Modifier.padding(vertical = 12.dp), contentAlignment = Alignment.CenterStart) {
                if (home && field.text.isEmpty()) Text("Message…", color = colors.onSurfaceVariant, fontSize = 17.sp, maxLines = 1)
                inner()
            }
        })
}
