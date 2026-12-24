package remote.composer

import kotlin.uuid.Uuid
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.put
import remote.*

internal data class Outgoing(
    val key: String,
    val text: String,
    val provider: String,
    val project: String?,
    val shared: SharedContent?,
    val expectedGoal: Goal?
) {
    private val id = Uuid.random().toString()
    val goalCommand = provider.substringBefore('-') == "codex" && Regex("^/goal(\\s|$)").containsMatchIn(text)

    fun preview(active: Turn?): Turn {
        val prompt = if (shared == null) text else "$text\n\n${shared.name}"
        return if (active == null) Turn(id, question = prompt, busy = true)
        else active.copy(queue = active.queue + QueuedMessage("", prompt))
    }

    suspend fun deliver(connection: Connection, turn: String?): HostReply {
        val action = if (turn == null) "send" else "queue"
        try {
            return connection.call(action, key) {
                put("request", id)
                put("text", text)
                if (goalCommand && expectedGoal != null) put("expectedGoal", Json.encodeToJsonElement(expectedGoal))
                if (turn != null) put("turn", turn)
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

internal fun Remote.changeQueue(name: String, message: QueuedMessage, text: String? = null) =
    turnAction(name) {
        put("turn", turn?.id ?: throw Problem("That message is no longer queued."))
        put("queuedId", message.id)
        put("expectedText", message.text)
        if (text != null) put("text", text)
    }

internal fun Remote.changeGoal(name: String, expected: Goal, text: String? = null) =
    turnAction(name) {
        put("expectedGoal", Json.encodeToJsonElement(expected))
        if (text != null) put("text", text)
    }
