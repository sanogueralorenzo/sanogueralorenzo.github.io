package com.sanogueralorenzo.voice.dictation

import android.content.Context
import androidx.core.content.edit
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

data class Transcript(val time: Long, val text: String)

@Inject
@SingleIn(AppScope::class)
class Transcripts(context: Context) {
    private val settings = context.getSharedPreferences("voice", Context.MODE_PRIVATE)
    private val stored = MutableStateFlow<List<Transcript>?>(
        if (settings.getBoolean("history", false)) emptyList() else null
    )
    val entries = stored.asStateFlow()

    fun remember(text: String) {
        stored.update { previous ->
            previous?.let { listOf(Transcript(System.currentTimeMillis(), text)) + it.take(49) }
        }
    }

    fun enable(enabled: Boolean) {
        settings.edit { putBoolean("history", enabled) }
        stored.value = if (enabled) emptyList() else null
    }
}
