package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.LifecycleStartEffect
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
fun App(remote: Remote) = Theme {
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
                val homeState = rememberSaveableStateHolder()
                if (!remote.connected && remote.screen != Screen.Settings) {
                    Text(if (remote.computer.isEmpty()) "Connecting…" else "Reconnecting…   Tap to retry",
                        Modifier.fillMaxWidth().background(colors.secondaryContainer)
                            .clickable { remote.refresh() }.padding(14.dp), fontSize = 13.sp)
                }
                BoxWithConstraints(Modifier.fillMaxSize()) {
                    remote.suggestion?.let { return@BoxWithConstraints Suggestion(remote, it) }
                    if (remote.screen == Screen.Settings) return@BoxWithConstraints Settings(remote)

                    val transcribing = remote.voice.state == Mic.Transcribing
                    val sending = remote.pending && remote.turn == null
                    val waiting = remote.waitingForReply
                    if (transcribing || sending || waiting) Loading(Modifier.align(Alignment.Center))
                    when {
                        transcribing -> Box(Modifier.align(Alignment.BottomCenter).padding(bottom = 20.dp)) {
                            Action(Symbol.Close, label = "Cancel transcription") { remote.voice.cancel() }
                        }
                        sending -> Unit
                        remote.onHome ->
                            homeState.SaveableStateProvider("home") { Home(remote) }
                        else -> Conversation(remote, maxWidth >= 780.dp, waiting)
                    }
                }
            }
        }
    }
}
