package com.sanogueralorenzo.voice.dictation

import android.content.Context
import com.sanogueralorenzo.voice.account.EncryptedFile
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject

data class Transcript(val time: Long, val text: String)

@Inject
@SingleIn(AppScope::class)
class Transcripts(context: Context) {
    private val file = EncryptedFile(context, "transcripts", "agent.transcripts")
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO.limitedParallelism(1))
    private val stored = MutableStateFlow<List<Transcript>?>(null)
    val entries = stored.asStateFlow()

    init {
        scope.launch {
            stored.value = runCatching {
                val array = JSONArray(file.read() ?: return@launch)
                List(array.length()) { i ->
                    val entry = array.getJSONObject(i)
                    Transcript(entry.getLong("time"), entry.getString("text"))
                }
            }.getOrNull()
        }
    }

    fun remember(text: String) {
        scope.launch {
            val previous = stored.value ?: return@launch
            save(listOf(Transcript(System.currentTimeMillis(), text)) + previous.take(49))
        }
    }

    fun enable(enabled: Boolean) {
        scope.launch {
            if (enabled) save(emptyList()) else {
                file.clear()
                stored.value = null
            }
        }
    }

    private fun save(items: List<Transcript>) {
        val data = JSONArray()
        items.forEach { data.put(JSONObject().put("time", it.time).put("text", it.text)) }
        runCatching { file.write(data.toString()) }.onSuccess { stored.value = items }
    }
}
