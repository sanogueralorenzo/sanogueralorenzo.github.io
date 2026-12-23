package remote.composer

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.*
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.*
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import remote.*

enum class Mic { Off, Starting, On, Appending, Transcribing }

class Voice(private val device: Device, private val scope: CoroutineScope, private val notice: (String) -> Unit) {
    private var job: Job? = null
    var state by mutableStateOf(Mic.Off)
        private set
    val recording get() = state == Mic.Starting || state == Mic.On

    private var onClip: ((SharedContent) -> Unit)? = null
    val recordingClip get() = recording && onClip != null

    fun level() = if (state == Mic.On) device.level() else 0f

    fun start(attach: ((SharedContent) -> Unit)? = null) {
        if (state != Mic.Off) return
        onClip = attach
        state = Mic.Starting
        record {
            device.start()
            state = Mic.On
            delay(120000)
            if (attach != null) finishClip() else {
                cancel()
                notice("Recording timed out. Nothing was sent.")
            }
        }
    }

    fun finishClip() {
        val attach = onClip ?: return
        if (state != Mic.On) return
        state = Mic.Appending
        record {
            val clip = device.finish().clip()
            onClip = null
            state = Mic.Off
            attach(clip)
        }
    }

    fun finish(connection: Connection, review: Boolean, append: (String) -> Unit) {
        if (state != Mic.On || recordingClip) return
        state = if (review) Mic.Appending else Mic.Transcribing
        record {
            val text = connection.dictate(device.finish())
            state = Mic.Off
            if (text.isBlank()) notice("No speech detected.") else append(text)
        }
    }

    private fun record(block: suspend () -> Unit) {
        job?.cancel()
        notice("")
        job = scope.launch {
            try {
                block()
            } catch (e: CancellationException) { throw e }
            catch (e: Exception) {
                cancel()
                notice((e as? Problem)?.message ?: "Couldn’t process audio. Try again.")
            }
        }
    }

    fun cancel() {
        if (state == Mic.Off) return
        job?.cancel()
        job = null
        onClip = null
        device.cancel()
        state = Mic.Off
    }
}

@Composable
fun RecordingBar(voice: Voice) {
    BoxWithConstraints(contentAlignment = Alignment.Center) {
        val compact = maxWidth < 110.dp
        when {
            voice.state == Mic.Starting -> Text(if (compact) "…" else "Starting…",
                maxLines = 1, color = colors.onSurfaceVariant, fontSize = 13.sp)
            else -> Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Box(Modifier.weight(1f)) { Signal(voice) }
                if (!compact) Timer()
            }
        }
    }
}

@Composable
private fun Timer() {
    var seconds by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) {
        while (true) { delay(1000); seconds++ }
    }
    Text("${seconds / 60}:${(seconds % 60).toString().padStart(2, '0')}",
        color = colors.onSurfaceVariant, fontFamily = FontFamily.Monospace, fontSize = 14.sp, letterSpacing = 1.sp)
}

@Composable
private fun Signal(voice: Voice) {
    var frame by remember { mutableIntStateOf(0) }
    val levels = remember(voice) { FloatArray(40) }
    LaunchedEffect(voice) {
        while (true) {
            val level = sqrt(voice.level() * 2f).coerceAtMost(1f)
            levels.copyInto(levels, 1, 0, levels.lastIndex)
            levels[0] = max(level, levels[1] * .84f)
            frame++
            delay(50)
        }
    }
    val accent = colors.primary
    Canvas(Modifier.fillMaxWidth().height(40.dp)) {
        val count = (size.width / 5.dp.toPx()).toInt().coerceIn(5, 71)
        val pitch = size.width / (count + 1)
        val phase = frame * .068f
        repeat(count) { i ->
            val t = (i + 1f) / (count + 1)
            val d = abs(t * 2 - 1)
            val amplitude = levels[abs(i - count / 2)]
            val shape = .11f + amplitude * .87f
            val h = size.height * .46f * shape.coerceIn(.02f, 1f)
            val x = size.width * t
            val y = center.y + size.height * .075f * sin(t * 8 - phase)
            val color = lerp(Color(0xFFFF5738), accent, t)
            drawLine(color.copy(alpha = color.alpha * (1 - .7f * d * d)),
                Offset(x - .36f * h, y + h), Offset(x + .36f * h, y - h), pitch * .62f, StrokeCap.Round)
        }
    }
}
