package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.LifecycleStartEffect
import kotlinx.coroutines.delay
import remote.composer.Mic
import remote.composer.Suggestion
import remote.conversation.Conversation
import remote.home.Home

@Composable
internal fun rememberRemote(link: String = "", watchAway: (String) -> Unit = {}, device: () -> Device): Remote {
    val scope = rememberCoroutineScope()
    val remote = remember { Remote(device(), scope, watchAway) }
    DisposableEffect(remote) {
        remote.start(link)
        onDispose { remote.close() }
    }
    return remote
}

@Composable
fun App(remote: Remote, tailscaleAction: @Composable () -> Unit = {}) = Theme {
    LifecycleStartEffect(remote) {
        remote.visibility(true)
        onStopOrDispose { remote.visibility(false) }
    }
    Surface(Modifier.fillMaxSize(), color = colors.surface) {
        Column(Modifier.safeDrawingPadding().imePadding()) {
            if (remote.notice.isNotEmpty()) {
                Row(Modifier.fillMaxWidth().background(colors.errorContainer).padding(start = 16.dp),
                    verticalAlignment = Alignment.CenterVertically) {
                    Text(remote.notice, Modifier.weight(1f), color = colors.onErrorContainer, fontSize = 14.sp)
                    Action(Symbol.Close) { remote.notice = "" }
                }
            }
            if (remote.screen == Screen.Pair) Pairing(remote)
            else {
                if (remote.screen != Screen.Settings) ConnectionStatus(remote, tailscaleAction)
                BoxWithConstraints(Modifier.fillMaxSize()) {
                    remote.suggestion?.let { return@BoxWithConstraints Suggestion(remote, it) }
                    if (remote.screen == Screen.Settings) return@BoxWithConstraints Settings(remote)

                    when {
                        remote.voice.state == Mic.Transcribing -> {
                            Loading(Modifier.align(Alignment.Center))
                            Box(Modifier.align(Alignment.BottomCenter).padding(bottom = 20.dp)) {
                                Action(Symbol.Close, label = "Cancel transcription") { remote.voice.cancel() }
                            }
                        }
                        remote.onHome && remote.pending -> Loading(Modifier.align(Alignment.Center))
                        remote.onHome -> Home(remote)
                        else -> Conversation(remote, maxWidth >= 780.dp)
                    }
                }
            }
        }
    }
}

@Composable
private fun ConnectionStatus(remote: Remote, tailscaleAction: @Composable () -> Unit) {
    if (!remote.visible || remote.connected) return
    if (remote.loading) {
        var show by remember { mutableStateOf(false) }
        LaunchedEffect(Unit) {
            delay(8000)
            show = true
        }
        if (!show) return
    }
    val bar = Modifier.fillMaxWidth().background(colors.secondaryContainer)
    if (remote.checkTailscale) {
        Column(bar.padding(horizontal = 14.dp).padding(top = 12.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            Text("Can’t reach your computer", fontSize = 14.sp)
            Text("Check Tailscale on both devices.", fontSize = 13.sp, color = colors.onSurfaceVariant)
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                tailscaleAction()
                TextButton(onClick = remote::refresh) { Text("Retry") }
            }
        }
    } else {
        Text("Offline · Tap to retry", bar.clickable { remote.refresh() }.padding(14.dp), fontSize = 13.sp)
    }
}
