package remote

import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.cos

@Composable
fun Loading(modifier: Modifier) {
    val motion = rememberInfiniteTransition()
    val phase by motion.animateFloat(0f, 1f, infiniteRepeatable(tween(1550, easing = LinearEasing)))
    val accent = colors.primary
    Canvas(modifier.size(54.dp).semantics {
        contentDescription = "Loading"
        progressBarRangeInfo = ProgressBarRangeInfo.Indeterminate
    }) {
        val unit = size.width / 24f
        repeat(3) { i ->
            val wave = .5f - .5f * cos((phase - i * .13f) * 2f * PI.toFloat())
            val lift = wave * wave * wave
            val middle = Offset(5f + 7f * i, 9f + 3f * i - 3f * lift) * unit
            val half = Offset(.6f, -1f) * ((if (i == 1) 8f else 5f) + 2f * lift) * unit
            drawLine(lerp(accent, Color(0xFFFF734C), lift), middle - half, middle + half,
                3.6f * unit, StrokeCap.Round)
        }
    }
}
