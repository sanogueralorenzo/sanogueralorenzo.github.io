package remote

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp

@Composable
fun Home(remote: Remote) {
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 680.dp).fillMaxWidth().padding(start = 24.dp, top = 8.dp, end = 12.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.SpaceBetween) {
            Glyph(Symbol.Brand, colors.primary, 21)
            Action(Symbol.Settings, !remote.pending) { remote.settings() }
        }
        Box(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState()).padding(24.dp),
            contentAlignment = Alignment.Center) {
            when {
                remote.pending -> Heading("Finding your thread…")
                remote.writing -> Writing(remote, home = true)
                !remote.connected -> Unit
                remote.provider !in remote.providers -> Text("Codex unavailable")
                else -> Voice(remote)
            }
        }
        if (!remote.pending) Composer(remote)
    }
}
