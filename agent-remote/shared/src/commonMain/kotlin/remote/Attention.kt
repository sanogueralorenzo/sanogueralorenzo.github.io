package remote

import kotlinx.coroutines.flow.MutableSharedFlow

internal val resultUpdates = MutableSharedFlow<Unit>(extraBufferCapacity = 1)

data class ResultAlert(val event: String, val title: String, val preview: String)

suspend fun Device.awaitResult(key: String): ResultAlert? {
    val link = load().ifEmpty { return null }
    val connection = Connection(this, link)
    try {
        while (true) {
            val update = retryRead { connection.call("attention", key) }
            if (!update.done) continue
            if (load() != link) return null
            resultUpdates.tryEmit(Unit)
            if (update.event.isEmpty()) return null
            val agent = key.substringBefore(':').displayName()
            val title = when (update.outcome) {
                "approval" -> "$agent needs approval"
                "error" -> "$agent couldn’t finish"
                "finished" -> "$agent finished"
                else -> return null
            }
            val text = if (update.outcome == "finished") update.preview.resultPreview() else update.preview
            return ResultAlert(update.event, title, text)
        }
    } catch (e: Problem) {
        if (e.terminal) return null
        throw e
    } finally {
        connection.close()
    }
}
