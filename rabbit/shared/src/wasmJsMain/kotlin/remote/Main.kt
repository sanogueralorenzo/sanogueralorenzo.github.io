@file:OptIn(kotlin.js.ExperimentalWasmJsInterop::class, androidx.compose.ui.ExperimentalComposeUiApi::class)

package remote

import androidx.compose.ui.window.ComposeViewport
import io.ktor.client.engine.js.Js
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException
import kotlin.io.encoding.Base64

private external fun readConnection(): String
private external fun saveConnection(value: String)
private external fun readOpenThread(): String
private external fun saveOpenThread(value: String)
private external fun readRecentHours(): Int
private external fun saveRecentHours(hours: Int)
private external fun cameraAvailableOnDevice(): Boolean
private external fun pickAttachment(source: String, done: (String, String, String) -> Unit)
private external fun invitation(): String
private external fun record(ready: () -> Unit, failed: () -> Unit)
private external fun recordingLevel(): Float
private external fun stopRecording(ready: (String, String) -> Unit, failed: () -> Unit)
private external fun cancelRecording()

private object BrowserDevice : Device {
    override val cameraAvailable get() = cameraAvailableOnDevice()
    override suspend fun pick(source: Attachment) = pickAttachmentResult { pickAttachment(source.name, it) }

    override var recentHours: Int
        get() = readRecentHours()
        set(value) = saveRecentHours(value)

    override var openThread: String
        get() = readOpenThread()
        set(value) = saveOpenThread(value)

    override fun load() = readConnection()
    override fun save(value: String) = saveConnection(value)
    override fun engine(certificate: String) = Js.create()
    override suspend fun start(): Unit = suspendCancellableCoroutine { task ->
        record({ if (task.isActive) task.resume(Unit) else cancelRecording() }, {
            if (task.isActive) task.resumeWithException(Problem("Allow microphone access in your browser."))
        })
    }
    override fun level() = recordingLevel()
    override suspend fun finish(): Recording = suspendCancellableCoroutine { task ->
        stopRecording({ mime, bytes -> if (task.isActive) task.resume(Recording(mime, Base64.decode(bytes))) },
            { if (task.isActive) task.resumeWithException(Problem("No recording available.")) })
    }
    override fun cancel() = cancelRecording()
}

fun main() {
    ComposeViewport {
        App(rememberRemote(invitation()) { BrowserDevice })
    }
}
