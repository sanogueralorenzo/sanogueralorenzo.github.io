package com.sanogueralorenzo.voice.delegation

import android.content.Context
import com.sanogueralorenzo.voice.account.EncryptedFile
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

data class AgentStatus(
    val address: String? = null,
    val busy: Boolean = false,
    val message: String? = null,
    val open: String? = null
)

@Inject
@SingleIn(AppScope::class)
class AgentLink(private val context: Context) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val credentials by lazy { EncryptedFile(context, "agent", "voice.agent") }
    private val current = MutableStateFlow(AgentStatus(busy = true))
    val state = current.asStateFlow()
    internal var host: Host? = null
        private set
    private val alerts = Alerts(context)

    internal fun refreshAlerts() = alerts.attach(host)

    init {
        scope.launch {
            try {
                host = withContext(Dispatchers.IO) { credentials.read()?.let(::Host) }
                current.value = AgentStatus(host?.address)
                alerts.attach(host)
            } catch (_: Exception) {
                current.value = AgentStatus(message = "Pair Agent again.")
            }
        }
    }

    fun pair(code: String) {
        if (current.value.busy) return
        current.value = AgentStatus(busy = true, message = "Checking the host…")
        scope.launch {
            try {
                val target = withContext(Dispatchers.IO) { Host(code) }
                withContext(Dispatchers.IO) {
                    target.post("check").execute().use { check(it.isSuccessful) }
                    credentials.write(code)
                }
                alerts.attach(target)
                host = target
                current.value = AgentStatus(target.address)
            } catch (_: Exception) {
                current.value = AgentStatus(message = "Couldn’t pair. Check the code, local network access and agent-run serve.")
            }
        }
    }

    fun forget() {
        if (current.value.busy) return
        alerts.attach(null)
        host?.let { android.webkit.WebStorage.getInstance().deleteOrigin(it.origin) }
        host = null
        current.value = AgentStatus(busy = true)
        scope.launch {
            withContext(Dispatchers.IO) { credentials.clear() }
            current.value = AgentStatus()
        }
    }

    internal suspend fun send(target: Host, replyTo: String?, transcribe: suspend () -> String): Boolean {
        if (target !== host || current.value.busy) return false
        val message = if (replyTo == null) "Sending task…" else "Sending reply…"
        current.value = AgentStatus(target.address, busy = true, message = message)
        scope.launch {
            try {
                val prompt = transcribe()
                val session = withContext(Dispatchers.IO) { target.send(prompt, replyTo) }
                current.value = AgentStatus(target.address, open = session)
            } catch (e: Exception) {
                current.value = AgentStatus(target.address, message = e.message ?: "Couldn’t send. Check Sessions before retrying.")
            }
        }.join()
        return true
    }

    fun opened() {
        current.value = current.value.copy(open = null)
    }
}
