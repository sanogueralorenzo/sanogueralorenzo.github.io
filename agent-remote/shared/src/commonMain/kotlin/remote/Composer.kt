package remote

import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.key.*
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay

@Composable
fun Composer(remote: Remote) {
    val mic = remote.mic
    val hasText = remote.draft.isNotBlank()
    val ready = remote.canSubmit && hasText
    val choosing = remote.activeTurn != null && hasText && mic == Mic.Off
    Row(Modifier.widthIn(max = 648.dp).fillMaxWidth().padding(horizontal = 16.dp, vertical = 15.dp)
        .border(1.dp, if (mic != Mic.Off) colors.primary else colors.onSurface.copy(.23f), RoundedCornerShape(28.dp))
        .padding(5.dp), verticalAlignment = Alignment.CenterVertically) {
        if (mic != Mic.Off) {
            var time by remember { mutableIntStateOf(0) }
            LaunchedEffect(mic) { while (mic == Mic.On) { delay(1000); time++ } }
            Action(Symbol.Close) { remote.cancelVoice() }
            Text(when (mic) {
                Mic.On -> "Listening   ${time / 60}:${(time % 60).toString().padStart(2, '0')}"
                Mic.Starting -> "Starting microphone…"
                else -> "Transcribing…"
            }, Modifier.weight(1f), color = colors.primary)
            Action(Symbol.Check, mic == Mic.On, true) { remote.dictate() }
        } else {
            val hint = when {
                remote.screen == Screen.Home -> "Type a request…"
                remote.activeTurn != null -> "Queue or steer…"
                else -> "Follow up…"
            }
            key(remote.key) {
                val field = remote.editor
                BasicTextField(state = field, enabled = !remote.pending, modifier = Modifier.weight(1f).padding(start = 14.dp, end = 4.dp)
                    .semantics { contentDescription = hint }.onPreviewKeyEvent {
                        if (it.type == KeyEventType.KeyDown && it.key == Key.Enter && (it.isCtrlPressed || it.isMetaPressed)) {
                            remote.send(queue = choosing && it.isShiftPressed)
                            true
                        } else false
                    }, textStyle = TextStyle(color = colors.onSurface, fontSize = 16.sp, lineHeight = 22.sp),
                    lineLimits = TextFieldLineLimits.MultiLine(maxHeightInLines = 5), cursorBrush = SolidColor(colors.primary),
                    decorator = { inner ->
                        Box(Modifier.padding(vertical = 9.dp)) {
                            if (field.text.isEmpty()) Text(hint, color = colors.onSurfaceVariant, fontSize = 16.sp, lineHeight = 22.sp)
                            inner()
                        }
                    })
            }
            if (remote.screen == Screen.Home) {
                if (remote.draft.isNotEmpty()) Action(Symbol.Close) {
                    remote.draft = ""
                    remote.notice = ""
                }
            } else Action(Symbol.Mic, remote.connected && !remote.pending) { remote.dictate() }
        }
        when {
            choosing -> {
                TextButton(enabled = ready, onClick = { remote.send(queue = true) }) { Text("Queue") }
                Pill("Steer", active = true, enabled = ready) { remote.send() }
            }
            remote.turn?.canStop == true -> Action(Symbol.Stop, remote.connected && !remote.pending, true) { remote.command("stop") }
            mic == Mic.Off -> Action(Symbol.Send, ready, true) { remote.send() }
        }
    }
}
