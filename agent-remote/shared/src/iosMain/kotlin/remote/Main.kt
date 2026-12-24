@file:OptIn(kotlinx.cinterop.ExperimentalForeignApi::class)

package remote

import androidx.compose.runtime.DisposableEffect
import androidx.compose.ui.window.ComposeUIViewController
import io.ktor.client.engine.darwin.Darwin
import androidx.lifecycle.compose.LifecycleStartEffect
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import platform.Foundation.*
import platform.UIKit.UIViewController
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException
import kotlin.io.encoding.Base64

interface Phone {
    fun cameraAvailable(): Boolean
    fun pick(source: String, done: (String, String, String) -> Unit)
    fun onResult(handler: ((String) -> Unit)?)
    fun watch(key: String)
    fun view(key: String)
    fun load(): String
    fun save(value: String)
    fun trust(challenge: NSURLAuthenticationChallenge, certificate: String): Boolean
    fun record(done: (Boolean) -> Unit)
    fun level(): Float
    fun finish(): String
    fun cancel()
}

private class IOSDevice(val phone: Phone) : Device {
    override val cameraAvailable get() = phone.cameraAvailable()
    override suspend fun pick(source: Attachment) = pickAttachmentResult { phone.pick(source.name, it) }

    override var recentHours: Int
        get() = NSUserDefaults.standardUserDefaults.integerForKey("recentHours").toInt()
        set(value) { NSUserDefaults.standardUserDefaults.setInteger(value.toLong(), forKey = "recentHours") }

    override var openThread: String
        get() = NSUserDefaults.standardUserDefaults.stringForKey("openThread").orEmpty()
        set(value) { NSUserDefaults.standardUserDefaults.setObject(value, forKey = "openThread") }

    override fun load() = phone.load()
    override fun save(value: String) = phone.save(value)
    override fun engine(certificate: String) = Darwin.create {
        if (certificate.isNotBlank()) handleChallenge { _, _, challenge, complete ->
            val trust = challenge.protectionSpace.serverTrust
            if (trust != null && phone.trust(challenge, certificate)) {
                complete(NSURLSessionAuthChallengeUseCredential, NSURLCredential.credentialForTrust(trust))
            } else complete(NSURLSessionAuthChallengeCancelAuthenticationChallenge, null)
        }
    }

    override suspend fun start() = suspendCancellableCoroutine<Unit> { task ->
        phone.record {
            if (!task.isActive) phone.cancel()
            else if (it) task.resume(Unit)
            else task.resumeWithException(Problem("Allow microphone access in Settings to dictate."))
        }
    }

    override fun level() = phone.level()
    override suspend fun finish() = Recording("audio/mp4", Base64.decode(phone.finish()))
    override fun cancel() = phone.cancel()
}

class ResultWatch(phone: Phone) {
    private val device = IOSDevice(phone)
    private var job: Job? = null

    fun start(key: String, complete: (ResultAlert?, Boolean) -> Unit) {
        job = MainScope().launch {
            try {
                complete(device.awaitResult(key), true)
            } catch (e: CancellationException) {
                throw e
            } catch (_: Exception) {
                complete(null, false)
            }
        }
    }

    fun cancel() { job?.cancel() }
}

fun controller(phone: Phone): UIViewController = ComposeUIViewController {
    val remote = rememberRemote(watchAway = phone::watch) { IOSDevice(phone) }
    DisposableEffect(remote) {
        phone.onResult(remote::openResult)
        onDispose { phone.onResult(null) }
    }
    LifecycleStartEffect(remote.key) {
        if (remote.key.isNotEmpty()) phone.view(remote.key)
        onStopOrDispose {}
    }
    App(remote) { TailscaleAction(remote) }
}
