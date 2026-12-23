package remote

import io.ktor.client.HttpClient
import io.ktor.client.engine.HttpClientEngine
import io.ktor.client.plugins.HttpResponseValidator
import io.ktor.client.plugins.HttpTimeout
import io.ktor.client.request.bearerAuth
import io.ktor.client.request.post
import io.ktor.client.request.setBody
import io.ktor.client.statement.bodyAsText
import io.ktor.http.ContentType
import io.ktor.http.contentType
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

@Serializable
data class SharedContent(val name: String, val type: String = "", val data: String = "")

@Serializable
data class Session(
    val key: String,
    val busy: Boolean = false,
    val waiting: Boolean = false,
    val title: String = "",
    val updated: Long = 0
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
    val other: Session? = null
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
data class Result(
    val token: String = "",
    val error: String = "",
    val computer: String = "",
    val workspace: String = "",
    val available: Map<String, String> = emptyMap(),
    val defaultProvider: String = "codex",
    val session: Session? = null,
    val home: Directory? = null,
    val expanded: Boolean? = null,
    val writerConflict: Boolean = false,
    val inspect: Boolean = false,
    val done: Boolean = false,
    val summary: String = "",
    val choices: List<Session> = emptyList(),
    val version: Long = 0,
    val text: String = "",
    val turn: Turn? = null
)

data class Recording(val type: String, val bytes: ByteArray)

interface Device {
    fun load(): String
    fun save(value: String)
    fun engine(certificate: String): HttpClientEngine
    suspend fun start()
    fun level(): Float
    suspend fun finish(): Recording
    fun cancel()
}

class Problem(message: String, val status: Int = 0) : Exception(message)

class Connection(device: Device, link: String) {
    private val origin = link.substringBefore('#').trimEnd('/')
    private val credential = link.substringAfter('#', "")
    private val secret = credential.substringBefore('.')
    private val certificate = credential.substringAfter('.', "")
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

    suspend fun call(
        action: String,
        key: String = "",
        since: Long = 0,
        force: Boolean = false,
        text: String = "",
        provider: String = "",
        project: String? = null,
        expanded: Boolean? = null,
        request: String = "",
        turn: Turn? = null,
        allow: Boolean = false,
        focus: String = "",
        choice: String = "",
        shared: SharedContent? = null,
        recording: Recording? = null
    ): Result {
        val response = client.post(origin + if (recording == null) "/api" else "/dictate") {
            if (action != "pair") bearerAuth(secret)
            if (recording != null) {
                contentType(ContentType.parse(recording.type))
                setBody(recording.bytes)
            } else {
                contentType(ContentType.Application.Json)
                setBody(buildJsonObject {
                    put("action", action)
                    if (action == "pair") put("code", secret)
                    put("key", key)
                    put("since", since)
                    put("force", force)
                    put("text", text)
                    if (focus.isNotBlank()) put("focus", focus)
                    if (choice.isNotBlank()) put("choice", choice)
                    if (shared != null) put("shared", json.encodeToJsonElement(shared))
                    put("provider", provider)
                    if (expanded != null) put("expanded", expanded)
                    if (project != null) put("project", project)
                    put("request", request)
                    put("turn", turn?.id)
                    put("approvalId", turn?.approvalId)
                    put("allow", allow)
                }.toString())
            }
        }
        val result = json.decodeFromString<Result>(response.bodyAsText())
        if (response.status.value != 200) throw Problem(result.error.ifBlank { "Check your connection to the host." }, response.status.value)
        return result
    }

    fun close() = client.close()
}
