package remote.composer

import kotlin.uuid.Uuid
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.put
import remote.*

internal data class DraftMessage(
    val key: String,
    val text: String,
    val provider: String,
    val project: String?,
    val shared: SharedContent?
)

private val goalPrefix = Regex("^/goal(\\s|$)")

internal class Outgoing(val message: DraftMessage, private val expectedGoal: Goal?) {
    private val id = Uuid.random().toString()
    private val goalCommand = message.provider.isCodex && goalPrefix.containsMatchIn(message.text)

    fun preview(current: Turn?, active: Turn?): Turn? {
        if (goalCommand && message.key.isNotEmpty()) return current
        val text = message.text
        val shared = message.shared
        val prompt = if (shared == null) text else "$text\n\n${shared.name}"
        return if (active == null) Turn(id, question = prompt, busy = true)
        else active.copy(queue = active.queue + QueuedMessage("", prompt))
    }

    suspend fun deliver(connection: Connection, turn: String?): HostReply {
        val (key, text, provider, project, shared) = message
        val queue = turn != null && !goalCommand
        val action = if (queue) "queue" else "send"
        try {
            return connection.call(action, key) {
                put("request", id)
                put("text", text)
                if (goalCommand && expectedGoal != null) put("expectedGoal", Json.encodeToJsonElement(expectedGoal))
                if (queue) put("turn", turn)
                if (shared != null) put("shared", Json.encodeToJsonElement(shared))
                if (key.isEmpty()) {
                    put("provider", provider)
                    if (project != null) put("project", project)
                }
            }
        } catch (e: CancellationException) { throw e }
        catch (e: Problem) { throw e }
        catch (_: Exception) {
            delay(750)
            return connection.call("receipt") { put("request", id) }
        }
    }
}

internal fun Remote.stop(task: Turn) = turnAction("stop") {
    put("turn", task.id)
}
