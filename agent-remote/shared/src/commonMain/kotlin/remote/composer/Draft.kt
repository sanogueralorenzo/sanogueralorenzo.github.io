package remote.composer

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.text.input.setTextAndPlaceCursorAtEnd
import androidx.compose.runtime.*
import remote.*

internal class Draft {
    private var retry: Outgoing? = null
    val input = TextFieldState()
    var shared by mutableStateOf<SharedContent?>(null)
        private set
    val empty get() = shared == null && text.isEmpty()
    var link by mutableStateOf<String?>(null)
    var text: String
        get() {
            val url = link ?: return input.text.toString()
            val body = input.text.toString()
            if (body.isBlank()) return url
            return body.trimEnd() + " " + url
        }
        set(value) {
            link = null
            input.setTextAndPlaceCursorAtEnd(value)
        }

    fun attach(content: SharedContent?) {
        shared = content
        retry = null
    }

    fun clear() {
        text = ""
        attach(null)
    }

    fun prepare(key: String, provider: String, project: String?, choice: String): Outgoing? {
        val prompt = text.trim()
        if (prompt.isEmpty()) return null
        val message = Outgoing(key, prompt, provider, project, choice, shared)
        return retry?.takeIf { it == message } ?: message
    }

    suspend fun deliver(message: Outgoing, connection: Connection, focus: String, turn: String?): HostReply {
        retry = null
        try {
            return message.deliver(connection, focus, turn)
        } catch (e: Exception) {
            if (e !is Problem) retry = message
            throw e
        }
    }

    fun appendSpeech(text: String) {
        val body = input.text.toString().trimEnd()
        val combined = if (body.isEmpty()) text else "$body $text"
        input.setTextAndPlaceCursorAtEnd("$combined ")
    }

    suspend fun detectPaste() {
        var previous = input.text.length
        snapshotFlow { input.text.toString() }.collect { value ->
            val pasted = value.length - previous >= 8
            previous = value.length
            if (!pasted || link != null) return@collect
            val raw = value.trim()
            val url = raw.pastedLink() ?: return@collect
            val first = raw == url || raw.startsWith("$url ") || raw.startsWith("$url\n")
            if (!first && !raw.endsWith(" $url") && !raw.endsWith("\n$url")) return@collect
            link = url
            input.setTextAndPlaceCursorAtEnd(if (first) raw.removePrefix(url).trimStart() else raw.removeSuffix(url))
        }
    }
}
