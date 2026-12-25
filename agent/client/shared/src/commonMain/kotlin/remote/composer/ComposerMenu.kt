package remote.composer

import androidx.compose.foundation.clickable
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun ComposerMenu(remote: Remote) {
    var open by remember { mutableStateOf(false) }
    val focus = LocalFocusManager.current
    Action(Symbol.New, remote.canAttach) {
        focus.clearFocus()
        open = true
    }
    if (!open) return
    ModalBottomSheet(
        onDismissRequest = { open = false },
        sheetState = rememberBottomSheetState(
            initialValue = SheetValue.Hidden,
            enabledValues = setOf(SheetValue.Hidden, SheetValue.Expanded)
        ),
        sheetMaxWidth = 520.dp,
        containerColor = colors.surface,
        dragHandle = null
    ) {
        Row(Modifier.fillMaxWidth().padding(top = 6.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically) {
            MenuHeading("Attach to message", Modifier.weight(1f))
            Action(Symbol.Close) { open = false }
        }
        FlowRow(Modifier.fillMaxWidth().padding(horizontal = 10.dp)) {
            fun pick(source: Attachment) {
                open = false
                remote.pick(source)
            }
            if (remote.cameraAvailable) {
                Tool(Symbol.Camera) { pick(Attachment.Camera) }
                Tool(Symbol.Video) { pick(Attachment.Video) }
            }
            Tool(Symbol.Audio) {
                open = false
                remote.voice.start(remote.editor::attach)
            }
            Tool(Symbol.Gallery) { pick(Attachment.Gallery) }
            Tool(Symbol.Files) { pick(Attachment.Files) }
        }
        Spacer(Modifier.height(12.dp))
    }
}

@Composable
private fun FlowRowScope.Tool(icon: Symbol, click: () -> Unit) {
    Column(Modifier.widthIn(min = 60.dp).weight(1f).clip(CircleShape).clickable(role = Role.Button, onClick = click)
        .padding(vertical = 9.dp), horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(5.dp)) {
        Glyph(icon)
        Text(icon.label, fontSize = 13.sp, fontWeight = FontWeight.Medium)
    }
}

@Composable
private fun MenuHeading(title: String, modifier: Modifier = Modifier) {
    Box(modifier.padding(start = 20.dp).semantics(mergeDescendants = true) { heading() }) {
        Eyebrow(title)
    }
}
