package remote.composer

import kotlin.uuid.Uuid
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.put
import remote.*

internal data class DraftMessage(val text: String, val target: String?, val steer: Boolean, val shared: SharedContent?)

internal class Outgoing(val message: DraftMessage) {
    val id = Uuid.random().toString()

    suspend fun deliver(connection: Connection) {
        try {
            connection.call("send", message.target.orEmpty()) {
                put("request", id)
                put("text", message.text)
                put("steer", message.steer)
                message.shared?.let { put("shared", Json.encodeToJsonElement(it)) }
            }
        } catch (e: CancellationException) { throw e }
        catch (e: Problem) { throw e }
        catch (_: Exception) {
            delay(750)
            connection.call("receipt", id)
        }
    }
}
