package com.sanogueralorenzo.voice.dictation

import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

data class Transcript(val time: Long, val text: String)

@Inject
@SingleIn(AppScope::class)
class Transcripts {
    private val stored = MutableStateFlow<List<Transcript>?>(null)
    val entries = stored.asStateFlow()

    fun remember(text: String) {
        stored.update { previous ->
            previous?.let { listOf(Transcript(System.currentTimeMillis(), text)) + it.take(49) }
        }
    }

    fun enable(enabled: Boolean) {
        stored.value = if (enabled) emptyList() else null
    }
}
