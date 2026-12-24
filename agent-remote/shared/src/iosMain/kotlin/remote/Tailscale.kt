package remote

import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.*
import androidx.compose.ui.platform.LocalUriHandler

@Composable
internal fun TailscaleAction(remote: Remote) {
    var show by remember { mutableStateOf(false) }
    TextButton(onClick = { show = true }) { Text("Auto-connect") }
    if (!show) return
    val links = LocalUriHandler.current
    AlertDialog(
        onDismissRequest = { show = false },
        title = { Text("Connect on open") },
        text = {
            Text("In Shortcuts, create an App automation for when Agent Remote opens. Choose Run Immediately and add Tailscale’s Connect action.\n\nTo connect just this time, turn on Tailscale and return here.")
        },
        confirmButton = {
            TextButton(onClick = {
                show = false
                try {
                    links.openUri("shortcuts://")
                } catch (_: IllegalArgumentException) {
                    remote.notice = "Install Shortcuts to set up automatic connections."
                }
            }) { Text("Open Shortcuts") }
        },
        dismissButton = { TextButton(onClick = { show = false }) { Text("Close") } }
    )
}
