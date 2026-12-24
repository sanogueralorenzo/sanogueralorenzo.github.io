package remote.composer

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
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
    val focus: String,
    val choice: String,
    val shared: SharedContent?,
    val startGoal: Boolean,
    val turn: String?
) {
    private val id = Uuid.random().toString()

    fun preview(active: Turn?): Turn {
        if (startGoal && active != null) return active
        val prompt = if (shared == null) text else "$text\n\n${shared.name}"
        return if (active == null) Turn(id, question = prompt, busy = true)
        else active.copy(queue = active.queue + QueuedMessage("", prompt))
    }

    suspend fun deliver(connection: Connection): HostReply {
        val action = when {
            startGoal -> "startGoal"
            turn != null -> "queue"
            else -> "send"
        }
        try {
            return connection.call(action, key) {
                put("request", id)
                put("text", text)
                if (turn != null) put("turn", turn)
                if (shared != null) put("shared", Json.encodeToJsonElement(shared))
                if (key.isEmpty()) {
                    put("provider", provider)
                    if (project != null) put("project", project)
                    else {
                        if (focus.isNotBlank()) put("focus", focus)
                        if (choice.isNotBlank()) put("choice", choice)
                    }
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

@Composable
fun Suggestion(remote: Remote, result: HostReply) {
    Column(Modifier.fillMaxSize().padding(horizontal = 22.dp, vertical = 18.dp),
        horizontalAlignment = Alignment.CenterHorizontally) {
        Column(Modifier.weight(1f).widthIn(max = 540.dp).fillMaxWidth().verticalScroll(rememberScrollState()),
            verticalArrangement = Arrangement.Center) {
            Brand(28)
            Spacer(Modifier.height(20.dp))
            Heading(if (result.choices.isEmpty()) "Right now" else "Which task?")
            Spacer(Modifier.height(20.dp))
            if (result.summary.isNotBlank()) Text(result.summary, lineHeight = 25.sp)
            result.choices.forEach { task ->
                Text(task.title, Modifier.fillMaxWidth().clickable(enabled = remote.canSubmit) { remote.send(choice = task.key) }
                    .padding(vertical = 18.dp), fontSize = 18.sp, lineHeight = 24.sp, maxLines = 3)
                HorizontalDivider(color = colors.outlineVariant)
            }
        }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Action(Symbol.Close) { remote.suggestion = null }
            if (result.choices.isNotEmpty() && !result.inspect) {
                Pill("Start fresh", enabled = remote.canSubmit) { remote.send(choice = "new") }
            }
        }
    }
}
