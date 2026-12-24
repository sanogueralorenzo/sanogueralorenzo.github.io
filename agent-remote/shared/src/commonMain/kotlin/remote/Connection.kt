package remote

import io.ktor.client.HttpClient
import io.ktor.client.engine.HttpClientEngine
import io.ktor.client.plugins.HttpResponseValidator
import io.ktor.client.plugins.HttpTimeout
import io.ktor.client.request.HttpRequestBuilder
import io.ktor.client.request.bearerAuth
import io.ktor.client.request.post
import io.ktor.client.request.setBody
import io.ktor.client.statement.bodyAsText
import io.ktor.http.ContentType
import io.ktor.http.contentType
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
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
    val queued: Boolean = false,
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
    val writerConflict: Boolean = false,
    val inspect: Boolean = false,
    val done: Boolean = false,
    val event: String = "",
    val outcome: String = "",
    val preview: String = "",
    val summary: String = "",
    val choices: List<Session> = emptyList(),
    val version: Long = 0,
    val append: Boolean = false,
    val text: String = "",
    val turn: Turn? = null
)

data class Recording(val type: String, val bytes: ByteArray)

interface Device {
    val cameraAvailable: Boolean
    suspend fun pick(source: Attachment): SharedContent?
    var recentHours: Int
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

internal suspend fun retryRead(
    keepTrying: Boolean = false,
    onRetry: (Exception) -> Unit = {},
    read: suspend () -> HostReply
): HostReply {
    var backoff = 1000L
    while (true) {
        try {
            return read()
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            currentCoroutineContext().ensureActive()
            if (e is Problem && e.terminal) throw e
            if (!keepTrying && backoff > 4000) throw e
            onRetry(e)
            delay(backoff)
            backoff = (backoff * 2).coerceAtMost(15000)
        }
    }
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
            origin !in listOf("http://127.0.0.1:4188", "http://localhost:4188")) throw Problem("Use a secure pairing link.")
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

    suspend fun pair(): String {
        val token = call("pair").token
        if (token.isEmpty()) throw Problem("The host did not confirm pairing.")
        return origin + "/#" + token + if (certificate.isEmpty()) "" else "." + certificate
    }

    suspend fun call(action: String, key: String = "", fields: JsonObjectBuilder.() -> Unit = {}): HostReply =
        post("/api") {
            if (action != "pair") bearerAuth(secret)
            contentType(ContentType.Application.Json)
            setBody(buildJsonObject {
                put("action", action)
                if (action == "pair") put("code", secret)
                if (key.isNotBlank()) put("key", key)
                fields()
            }.toString())
        }

    suspend fun dictate(recording: Recording): String = post("/dictate") {
        bearerAuth(secret)
        contentType(ContentType.parse(recording.type))
        setBody(recording.bytes)
    }.text.trim()

    private suspend fun post(path: String, configure: HttpRequestBuilder.() -> Unit): HostReply {
        val response = client.post(origin + path, configure)
        val result = json.decodeFromString<HostReply>(response.bodyAsText())
        if (response.status.value != 200) throw Problem(result.error.ifBlank { "Check your connection to the host." }, response.status.value)
        return result
    }

    fun close() = client.close()
}
