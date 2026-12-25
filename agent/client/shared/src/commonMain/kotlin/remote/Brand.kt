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
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.sin

internal fun DrawScope.hare(fill: Color, eye: Color, ears: Float = 0f, kick: Float = 0f) {
    val silhouette = Path().apply {
        moveTo(0f, 68f)
        cubicTo(11f, 51f, 25f, 43f, 48f, 42f)
        cubicTo(22f, 37f + ears, 7f, 24f + ears, 2f, 10f + ears)
        cubicTo(26f, 11f + ears, 45f, 22f, 57f, 34f)
        cubicTo(48f, 22f, 44f, 10f, 46f - ears, 1f + ears * .45f)
        cubicTo(60f - ears, 6f, 71f, 17f, 76f, 31f)
        cubicTo(89f, 33f, 98f, 42f, 100f, 55f)
        cubicTo(100f, 61f, 92f, 63f, 82f, 63f)
        lineTo(74f, 63f)
        cubicTo(69f, 72f, 58f + kick, 89f, 35f + kick, 95f)
        quadraticTo(36f + kick, 84f, 45f, 72f)
        cubicTo(32f, 83f, 18f, 89f - kick, -kick, 89f - kick)
        quadraticTo(7f, 76f - kick, 23f, 66f)
        quadraticTo(12f, 69f, 0f, 68f)
        close()
    }
    drawPath(silhouette, fill)
    val tip = Offset(84f, 47f)
    drawLine(eye, Offset(76f, 41f), tip, 7f, StrokeCap.Round)
    drawLine(eye, tip, Offset(76f, 53f), 7f, StrokeCap.Round)
}

@Composable
fun Brand(size: Int) {
    val palette = colors
    Canvas(Modifier.size(size.dp)) {
        scale(this.size.width / 100f, pivot = Offset.Zero) {
            hare(palette.primary, palette.surface)
        }
    }
}

@Composable
fun Loading(modifier: Modifier) {
    val motion = rememberInfiniteTransition()
    val phase by motion.animateFloat(0f, 1f, infiniteRepeatable(tween(1250, easing = LinearEasing)))
    val palette = colors
    Canvas(modifier.size(76.dp).semantics {
        contentDescription = "Loading"
        progressBarRangeInfo = ProgressBarRangeInfo.Indeterminate
    }) {
        val t = ((phase - .12f) / .66f).coerceIn(0f, 1f)
        val lift = 4f * t * (1f - t)
        val stride = sin(2f * PI.toFloat() * t)
        val crouch = sin(PI.toFloat() * minOf(phase / .12f, (1f - phase) / .22f, 1f))
        withTransform({
            scale(size.width / 144f, size.width / 144f, Offset.Zero)
            translate(22f - 6f * stride, 34f - 25f * lift)
            rotate(-10f * stride, Offset(50f, 48f))
            scale(1f + .05f * crouch, 1f - .12f * crouch, Offset(50f, 95f))
        }) {
            hare(palette.primary, palette.surface, ears = 10f * stride, kick = 10f * lift)
        }
    }
}
