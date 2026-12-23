package remote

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
import kotlinx.coroutines.delay
import kotlin.math.*

@Composable
fun Voice(remote: Remote) {
    val mic = remote.mic
    val label = when (mic) {
        Mic.Starting -> "Starting mic…"
        Mic.On -> "Listening"
        Mic.Transcribing -> return
        Mic.Off, Mic.Appending -> "What’s next?"
    }
    BoxWithConstraints {
        if (maxHeight < 48.dp) return@BoxWithConstraints
        val showSignal = maxHeight >= 280.dp
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            if (showSignal) {
                Signal(remote, compact = false)
                Spacer(Modifier.height(36.dp))
            }
            Heading(label, true)
        }
    }
}

@Composable
fun RecordingBar(remote: Remote) {
    BoxWithConstraints(contentAlignment = Alignment.Center) {
        val compact = maxWidth < 110.dp
        when {
            remote.mic == Mic.Starting -> Text(if (compact) "…" else "Starting…",
                maxLines = 1, color = colors.onSurfaceVariant, fontSize = 13.sp)
            remote.screen == Screen.Home -> Timer()
            else -> Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Box(Modifier.weight(1f)) { Signal(remote, compact = true) }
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
private fun Signal(remote: Remote, compact: Boolean) {
    val mic = remote.mic
    val active = remote.recording
    var frame by remember { mutableIntStateOf(0) }
    val levels = remember(mic) { FloatArray(40) }
    LaunchedEffect(mic) {
        while (active) {
            val level = sqrt(remote.level() * 2f).coerceAtMost(1f)
            levels.copyInto(levels, 1, 0, levels.lastIndex)
            levels[0] = max(level, levels[1] * .84f)
            frame++
            delay(50)
        }
    }
    val accent = colors.primary
    val ink = colors.onSurfaceVariant
    Canvas(if (compact) Modifier.fillMaxWidth().height(40.dp) else Modifier.widthIn(max = 300.dp).fillMaxWidth().aspectRatio(1.54f)) {
        val count = if (compact) (size.width / 5.dp.toPx()).toInt().coerceIn(5, 71) else 39
        val pitch = size.width / (count + 1)
        val phase = frame * .068f
        repeat(count) { i ->
            val t = (i + 1f) / (count + 1)
            val d = abs(t * 2 - 1)
            val voice = levels[abs(i - count / 2)]
            val wave = sin(10f * t - phase) * .15f + cos(15f * t + phase * .6f) * .12f
            val shape = if (compact) .11f + voice * .87f else (1 - d * d) * (.60f + wave + .46f * voice)
            val h = size.height * .46f * shape.coerceIn(.02f, 1f)
            val x = size.width * t
            val y = center.y + size.height * .075f * sin(t * 8 - phase)
            val color = if (active) lerp(Color(0xFFFF5738), accent, t) else ink.copy(.4f)
            drawLine(color.copy(alpha = color.alpha * (1 - .7f * d * d)),
                Offset(x - .36f * h, y + h), Offset(x + .36f * h, y - h), pitch * .62f, StrokeCap.Round)
        }
    }
}
