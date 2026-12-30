package com.sanogueralorenzo.voice.delegation

import android.content.Context
import com.sanogueralorenzo.voice.account.EncryptedFile
import com.sanogueralorenzo.voice.dictation.VoiceApi
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.WebSocket
import org.json.JSONObject

data class AgentStatus(
    val address: String? = null,
    val busy: Boolean = false,
    val route: String? = null,
    val message: String? = null,
    val approval: String? = null,
    val decision: String? = null,
    val url: String? = null
)

@Inject
@SingleIn(AppScope::class)
class AgentLink(private val context: Context, private val api: VoiceApi) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val credentials by lazy { EncryptedFile(context, "agent", "voice.agent") }
    private val current = MutableStateFlow(AgentStatus(busy = true))
    val state = current.asStateFlow()
    private var host: Host? = null
    private var socket: WebSocket? = null
    private var job: Job? = null

    init {
        scope.launch {
            try {
                host = withContext(Dispatchers.IO) { credentials.read()?.let(::Host) }
                current.value = AgentStatus(host?.address)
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
                target.connect { _, _ -> withContext(Dispatchers.IO) { credentials.write(code) } }
                host = target
                current.value = AgentStatus(target.address)
            } catch (_: Exception) {
                current.value = AgentStatus(message = "Couldn’t pair. Check the code, local network access and agent-run serve.")
            }
        }
    }

    fun forget() {
        if (current.value.busy) return
        host = null
        current.value = AgentStatus(busy = true)
        scope.launch {
            withContext(Dispatchers.IO) { credentials.clear() }
            current.value = AgentStatus()
        }
    }

    fun delegate(audio: ByteArray): Boolean {
        val target = host ?: return false
        if (current.value.busy) return false
        current.value = AgentStatus(target.address, busy = true, message = "Transcribing…")
        job = scope.launch {
            var sent = false
            try {
                val prompt = api.transcribe(audio, shorten = false)
                current.value = current.value.copy(message = "Connecting…")
                target.connect { ws, events ->
                    socket = ws
                    check(ws.send(JSONObject().put("prompt", prompt).toString()))
                    sent = true
                    while (true) {
                        val event = JSONObject(events.receive())
                        val approval = event.optJSONObject("approval")
                        val previous = current.value
                        when (event.getString("state")) {
                            "started" -> {
                                val route = event.getJSONObject("route")
                                current.value = previous.copy(
                                    route = route.getString("provider") + " · " + route.getString("project"),
                                    message = "Working…"
                                )
                            }
                            "working" -> current.value = previous.copy(
                                url = event.getString("url"),
                                message = event.opt("progress") as? String ?: "Working…",
                                approval = approval?.getString("text"),
                                decision = approval?.getString("id")
                            )
                            "done" -> {
                                current.value = previous.copy(message = event.getString("answer"), url = event.getString("url"))
                                break
                            }
                            "stopped", "error" -> {
                                current.value = previous.copy(message = event.optString("message", "Stopped"))
                                break
                            }
                        }
                    }
                }
            } catch (_: Exception) {
                val message = when {
                    job?.isCancelled == true -> "Cancelled"
                    sent -> "Agent disconnected. Check the session before retrying."
                    else -> "Couldn’t send. Check your account and the Agent host."
                }
                current.value = current.value.copy(message = message)
            } finally {
                socket = null
                current.value = current.value.copy(busy = false, approval = null, decision = null)
            }
        }
        return true
    }

    fun decide(id: String, allow: Boolean) {
        if (current.value.decision != id) return
        val decision = JSONObject().put("id", id).put("allow", allow)
        socket?.send(JSONObject().put("approve", decision).toString())
        current.value = current.value.copy(approval = null, decision = null)
    }

    fun stop() {
        val connection = socket
        if (connection == null) job?.cancel()
        else {
            connection.send("\"stop\"")
            current.value = current.value.copy(message = "Stopping…", approval = null, decision = null)
        }
    }
}
