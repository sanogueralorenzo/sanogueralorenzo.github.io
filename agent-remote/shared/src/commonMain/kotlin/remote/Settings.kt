package remote

import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun Pairing(remote: Remote) {
    val link = remember { TextFieldState() }
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
        Column(Modifier.widthIn(max = 510.dp).verticalScroll(rememberScrollState()).padding(28.dp),
            verticalArrangement = Arrangement.spacedBy(18.dp)) {
            Brand(42)
            Eyebrow("Agent Remote")
            Heading("Connect your computer", true)
            Text("Paste a single-use link from your Agent Remote host. Only pair a computer you trust.",
                color = colors.onSurfaceVariant, lineHeight = 23.sp)
            BasicTextField(state = link, lineLimits = TextFieldLineLimits.SingleLine,
                textStyle = TextStyle(color = colors.onSurface, fontSize = 16.sp),
                modifier = Modifier.fillMaxWidth().border(1.dp, colors.outlineVariant, RoundedCornerShape(15.dp))
                    .semantics { contentDescription = "Pairing link" }.padding(horizontal = 16.dp, vertical = 15.dp),
                cursorBrush = SolidColor(colors.primary), decorator = { inner ->
                    if (link.text.isEmpty()) Text("Pairing link", color = colors.onSurfaceVariant, fontSize = 15.sp)
                    inner()
                })
            Pill(if (remote.pending) "Connecting…" else "Connect", active = true,
                enabled = !remote.pending && link.text.isNotBlank()) { remote.pair(link.text.toString()) }
        }
    }
}

internal val recentWindows = listOf(6, 12, 24, 48)

@Composable
fun Settings(remote: Remote) {
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(22.dp),
        verticalArrangement = Arrangement.spacedBy(20.dp)) {
        Action(Symbol.Back) { remote.home() }
        Eyebrow(if (remote.connected) "Connected" else "Offline", if (remote.connected) colors.secondary else colors.primary)
        Heading(remote.host.computer.ifEmpty { "Your computer" })
        if (remote.providers.size > 1) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                remote.providers.forEach { (id, label) ->
                    Pill(label, active = remote.provider == id) { remote.selectProvider(id) }
                }
            }
        }
        Eyebrow("Recent window")
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            for (hours in recentWindows) {
                Pill("${hours}h", active = remote.recentHours == hours) { remote.setRecentWindow(hours) }
            }
        }
        Eyebrow("Default folder")
        Text(remote.host.workspace)
        Text("The first project keyword in a new request selects its folder. Replies stay in the original thread.", color = colors.onSurfaceVariant)
        Text("Tap the field to type or the mic to dictate through ChatGPT. If you already have a draft, tap the square to review the combined message or the arrow to send.",
            color = colors.onSurfaceVariant)
        Pill("Disconnect device", enabled = !remote.pending) { remote.disconnect() }
    }
}
