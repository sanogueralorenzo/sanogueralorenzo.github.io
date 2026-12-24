package remote

import io.ktor.client.HttpClient
import io.ktor.client.engine.HttpClientEngine
import io.ktor.client.plugins.HttpResponseValidator
import io.ktor.client.plugins.HttpTimeout
import io.ktor.client.plugins.HttpTimeoutConfig
import io.ktor.client.plugins.timeout
import io.ktor.client.request.HttpRequestBuilder
import io.ktor.client.request.bearerAuth
import io.ktor.client.request.post
import io.ktor.client.request.preparePost
import io.ktor.client.request.setBody
import io.ktor.client.statement.HttpResponse
import io.ktor.client.statement.bodyAsChannel
import io.ktor.client.statement.bodyAsText
import io.ktor.http.ContentType
import io.ktor.http.contentType
import io.ktor.utils.io.readLine
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.channelFlow
import kotlinx.coroutines.flow.retryWhen
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObjectBuilder
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

@Serializable
data class Session(
    val key: String,
    val busy: Boolean = false,
    val waiting: Boolean = false,
    val title: String = "",
    val updated: Long = 0,
    val project: String = ""
) {
    val provider get() = key.substringBefore(':')
}

@Serializable
data class Project(val id: String, val name: String, val sessions: List<Session>)

@Serializable
data class Directory(
    val latest: List<Session> = emptyList(),
    val pinned: List<Session> = emptyList(),
    val projects: List<Project> = emptyList(),
    val other: List<Session> = emptyList()
)

@Serializable
data class QueuedMessage(val id: String, val text: String, val editable: Boolean = false)

@Serializable
data class Goal(val objective: String, val status: String, val createdAt: Long)

@Serializable
data class Turn(
    val id: String,
    val question: String,
    val answer: String = "",
    val steers: List<String> = emptyList(),
    val busy: Boolean = false,
    val stopped: Boolean = false,
    val error: String = "",
    val approval: String? = null,
    val approvalId: String? = null,
    val queue: List<QueuedMessage> = emptyList(),
    val canStop: Boolean = false
)

@Serializable
data class HostReply(
    val token: String = "",
    val error: String = "",
    val computer: String = "",
    val workspace: String = "",
    val available: Map<String, String> = emptyMap(),
    val defaultProvider: String = "codex",
    val session: Session? = null,
    val home: Directory? = null,
    val event: String = "",
    val outcome: String = "",
    val preview: String = "",
    val version: Long = 0,
    val watching: Boolean = false,
    val append: Boolean = false,
    val text: String = "",
    val goal: Goal? = null,
    val turn: Turn? = null
)

data class Recording(val type: String, val bytes: ByteArray)

interface Device {
    val cameraAvailable: Boolean
    suspend fun pick(source: Attachment): SharedContent?
    var recentHours: Int
    var openThread: String
    fun load(): String
    fun save(value: String)
    fun engine(certificate: String): HttpClientEngine
    suspend fun start()
    fun level(): Float
    suspend fun finish(): Recording
    fun cancel()
}

class Problem(message: String, val status: Int = 0) : Exception(message) {
    val terminal get() = status == 401 || status == 404
}

class Connection(device: Device, link: String) {
    private val origin = link.substringBefore('#').trimEnd('/')
    private val credential = link.substringAfter('#', "")
    private val secret = credential.substringBefore('.')
    private val certificate = credential.substringAfter('.', "")
    internal val tailscale = certificate.isNotEmpty() && origin.startsWith("https://100.") &&
        origin.substringAfter("100.").substringBefore('.').toIntOrNull() in 64..127
    private val json = Json { ignoreUnknownKeys = true }
    private val client: HttpClient

    init {
        if (!origin.matches(Regex("https://[a-zA-Z0-9.-]+(:[0-9]+)?")) &&
            !origin.matches(Regex("http://(127[.]0[.]0[.]1|localhost):[0-9]+"))) throw Problem("Use a secure pairing link.")
        if (!secret.matches(Regex("[a-zA-Z0-9_-]{16,64}"))) throw Problem("Paste the entire pairing link, including the code.")
        client = HttpClient(device.engine(certificate)) {
            followRedirects = false
            HttpResponseValidator {
                handleResponseExceptionWithRequest { cause, _ ->
                    if (cause !is Exception) throw Exception(cause)
                }
            }
            install(HttpTimeout) {
                connectTimeoutMillis = 10000
                socketTimeoutMillis = 65000
                requestTimeoutMillis = 60000
            }
        }
    }

    suspend fun pair(): String = try {
        val token = call("pair").token
        if (token.isEmpty()) throw Problem("The host did not confirm pairing.")
        origin + "/#" + token + if (certificate.isEmpty()) "" else "." + certificate
    } catch (e: Exception) {
        if (e is CancellationException || e is Problem || !tailscale) throw e
        throw Problem("Can’t reach your computer. Check Tailscale on both devices and try again.")
    } finally {
        close()
    }

    suspend fun call(action: String, key: String = "", fields: JsonObjectBuilder.() -> Unit = {}): HostReply =
        post("/api") { request(action, key, fields) }

    private fun HttpRequestBuilder.request(action: String, key: String, fields: JsonObjectBuilder.() -> Unit) {
        if (action != "pair") bearerAuth(secret)
        contentType(ContentType.Application.Json)
        setBody(buildJsonObject {
            put("action", action)
            if (action == "pair") put("code", secret)
            if (key.isNotBlank()) put("key", key)
            fields()
        }.toString())
    }

    internal fun updates(
        key: String,
        homeVersion: Long = 0,
        force: Boolean = false,
        attention: Boolean = false,
        keepTrying: () -> Boolean = { false },
        onRetry: (cause: Throwable, silent: Boolean) -> Unit = { _, _ -> }
    ): Flow<HostReply> {
        var backoff = 1000L
        return channelFlow {
            client.preparePost(origin + "/api") {
                request(if (attention) "attention" else "watch", key) {
                    if (key.isEmpty()) put("homeVersion", homeVersion)
                    if (force) put("force", true)
                }
                timeout { requestTimeoutMillis = HttpTimeoutConfig.INFINITE_TIMEOUT_MS }
            }.execute { response ->
                if (response.status.value != 200) response.reply()
                val channel = response.bodyAsChannel()
                var previous: HostReply? = null
                while (true) {
                    val line = withTimeoutOrNull(65000) { channel.readLine() } ?: error("Connection interrupted.")
                    if (line.isEmpty()) continue
                    backoff = 1000L
                    val update = json.decodeFromString<HostReply>(line)
                    val result = if (update.append) {
                        val last = previous?.turn
                        update.copy(append = false, goal = previous?.goal, turn = update.turn?.copy(
                            answer = last?.answer.orEmpty() + update.turn.answer, queue = last?.queue.orEmpty()))
                    } else update
                    previous = result
                    send(result)
                    if (!result.watching) return@execute
                }
            }
        }.retryWhen { cause, _ ->
            val silent = backoff <= 4000
            if (cause is Problem && cause.terminal || !silent && !keepTrying()) return@retryWhen false
            onRetry(cause, silent)
            delay(backoff)
            backoff = (backoff * 2).coerceAtMost(15000)
            true
        }
    }

    suspend fun dictate(recording: Recording): String = post("/dictate") {
        bearerAuth(secret)
        contentType(ContentType.parse(recording.type))
        setBody(recording.bytes)
    }.text.trim()

    private suspend fun post(path: String, configure: HttpRequestBuilder.() -> Unit) =
        client.post(origin + path, configure).reply()

    private suspend fun HttpResponse.reply(): HostReply {
        val result = json.decodeFromString<HostReply>(bodyAsText())
        if (status.value != 200) throw Problem(result.error.ifBlank { "Check your connection to the host." }, status.value)
        return result
    }

    fun close() = client.close()
}
