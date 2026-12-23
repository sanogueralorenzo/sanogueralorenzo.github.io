package remote

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay

data class ResultAlert(val event: String, val title: String, val preview: String)

suspend fun Device.awaitResult(key: String): ResultAlert? {
    val link = load().ifEmpty { return null }
    val connection = Connection(this, link)
    try {
        var backoff = 1000L
        while (true) {
            val update = try {
                connection.call("attention", key)
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (e is Problem && (e.expired || e.message?.startsWith("Thread no longer") == true)) return null
                if (backoff > 8000) throw e
                delay(backoff)
                backoff *= 2
                continue
            }
            backoff = 1000L
            if (!update.done) continue
            val turn = update.turn ?: return null
            if (load() != link) return null
            val title = when {
                turn.approval != null -> "Codex needs approval"
                turn.error.isNotBlank() -> "Codex couldn’t finish"
                else -> "Codex finished"
            }
            val text = turn.approval ?: turn.error.ifBlank { turn.answer.ifBlank { turn.question }.resultPreview() }
            return ResultAlert(turn.approvalId ?: turn.id, title, text.take(420))
        }
    } finally {
        connection.close()
    }
}
