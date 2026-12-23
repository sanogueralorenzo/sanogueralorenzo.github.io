package remote

import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Window
import androidx.compose.ui.window.application
import androidx.compose.ui.window.rememberWindowState

fun main() = application {
    val scope = rememberCoroutineScope()
    val remote = remember { Remote(DesktopDevice(), scope) }
    DisposableEffect(Unit) {
        remote.start("")
        onDispose { remote.close() }
    }
    Window(onCloseRequest = ::exitApplication, title = "Agent Remote", icon = RemoteIcon,
        state = rememberWindowState(width = 1080.dp, height = 760.dp)) {
        App(remote)
    }
}
