package remote

import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Window
import androidx.compose.ui.window.application
import androidx.compose.ui.window.rememberWindowState

fun main() = application {
    val remote = rememberRemote(System.getenv("AGENT_PAIR").orEmpty()) { DesktopDevice() }
    Window(onCloseRequest = ::exitApplication, title = "Agent", icon = RemoteIcon,
        state = rememberWindowState(width = 1080.dp, height = 760.dp)) {
        App(remote)
    }
}
