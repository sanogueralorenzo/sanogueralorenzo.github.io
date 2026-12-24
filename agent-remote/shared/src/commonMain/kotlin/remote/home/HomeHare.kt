package remote.home

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.snap
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.sin
import remote.Directory
import remote.Remote
import remote.colors

private enum class Activity(val label: String) {
    Resting("No active tasks"), Running("Work in progress"), Alert("Needs input")
}

private fun Directory.activity(): Activity {
    val sessions = sequence {
        yieldAll(pinned)
        for (project in projects) yieldAll(project.sessions)
        yieldAll(other)
    }
    var activity = Activity.Resting
    for (session in sessions) {
        if (session.waiting) return Activity.Alert
        if (session.busy) activity = Activity.Running
    }
    return activity
}

@Composable
internal fun HomeHare(remote: Remote, space: Dp, progress: () -> Float) {
    val inView by remember(progress) { derivedStateOf { progress() < .5f } }
    if (!inView) return
    val activity = remember(remote.directory) { remote.directory.activity() }
    val reduced = remote.reduceMotion
    val motion = if (reduced) snap<Float>() else tween<Float>(320)
    val run by animateFloatAsState(if (activity == Activity.Running) 1f else 0f, motion)
    val alert by animateFloatAsState(if (activity == Activity.Alert) 1f else 0f, motion)
    val time = remember(activity, reduced) { Animatable(if (reduced) 1f else 0f) }
    LaunchedEffect(time) {
        val duration = if (activity == Activity.Running) 1840 else 1240
        if (!reduced) time.animateTo(1f, tween(duration, easing = LinearEasing))
    }
    val palette = colors
    val height = minOf(space * .78f, 188.dp)
    Box(Modifier.fillMaxWidth().height(space), contentAlignment = Alignment.Center) {
        Canvas(Modifier.size(height * 1.4f, height)
            .graphicsLayer {
                val pull = progress()
                alpha = (1f - (pull - .27f) / .23f).coerceIn(0f, 1f)
                if (!reduced) {
                    translationX = size.width * pull * pull * 1.75f
                    translationY = -space.toPx() * pull * .55f
                }
            }
            .semantics { contentDescription = activity.label }) {
            val pull = if (reduced) 0f else (progress() * 2f).coerceIn(0f, 1f)
            val unit = minOf(size.width / 240f, size.height / 170f)
            translate(center.x, center.y + (46f + 20f * alert + 5f * run) * unit) {
                scale(unit, Offset.Zero) {
                    drawHare(palette.primary, palette.surface, palette.onSurface, time.value, run, alert, pull, activity == Activity.Running)
                }
            }
        }
    }
}

private inline fun DrawScope.shape(color: Color, path: Path.() -> Unit) = drawPath(Path().apply(path), color)

private fun DrawScope.oval(color: Color, x: Float, y: Float, rx: Float, ry: Float) {
    drawOval(color, Offset(x - rx, y - ry), Size(2 * rx, 2 * ry))
}

private fun DrawScope.drawHare(
    fur: Color, paper: Color, ink: Color, time: Float, run: Float, alert: Float, pull: Float, running: Boolean
) {
    val shade = lerp(fur, Color(0xFF651D10), .32f)
    val light = lerp(fur, Color(0xFFFFB46A), .32f)
    val phase = if (running) PI.toFloat() * 5f * time else PI.toFloat()
    val jump = (1f - cos(phase)) * .5f
    val sprint = run + (1f - run) * pull
    val reach = run * jump + (1f - run * jump) * pull
    val stride = reach * sin(phase)
    val push = reach + .26f * stride
    val land = reach - .26f * stride
    val look = alert * (1f - pull)
    val settle = sin(PI.toFloat() * time) * (1f - sprint)
    val lift = 29f * reach
    val headX = 34f + 13f * reach - 25f * look
    val headY = -24f - 9f * sprint - 8f * reach - 36f * look - 4f * settle
    val hip = -24f + 8f * look - 7f * reach
    val back = -53f - 3f * settle + 3f * reach

    oval(ink.copy(alpha = .07f * (1f - pull)), 0f, 1f, 68f - 18f * reach, 4f - reach)
    if (reach > 0f) {
        val trail = fur.copy(alpha = reach * .52f)
        drawLine(trail, Offset(-111f, -55f), Offset(-88f, -55f), 2.6f, StrokeCap.Round)
        drawLine(trail, Offset(-100f, -65f), Offset(-82f, -65f), 2.6f, StrokeCap.Round)
        oval(trail, -118f, -55f, 1.6f, 1.6f)
    }
    withTransform({
        translate(-10f * stride, -lift)
        rotate(-14f * stride - 4f * reach, Offset(0f, -25f))
    }) {
        val tail = hip - 32f
        val leg = 46f * push
        val foot = 52f + 30f * land - 26f * look
        val ankle = hip + 10f - leg - 6f * stride
        val tailY = -19f - 14f * sprint - 6f * stride
        oval(light, tail, tailY, 10f, 10f)
        shape(paper.copy(alpha = .56f)) {
            moveTo(tail - 8f, tailY)
            quadraticTo(tail - 5f, tailY - 10f, tail, tailY - 7f)
            quadraticTo(tail - 5f, tailY - 5f, tail - 8f, tailY)
        }
        drawLine(shade, Offset(hip, -20f), Offset(ankle - 7f, 9f * reach - 5f - stride * 9f), 9f, StrokeCap.Round)
        drawLine(shade, Offset(13f, -13f), Offset(foot - 17f + 19f * look, -5f + 10f * reach - stride * 7f), 10f, StrokeCap.Round)
        shape(fur) {
            moveTo(hip - 32f, -20f)
            cubicTo(hip - 32f, back, hip - 1f, back - 10f, 0f, back + 5f)
            quadraticTo(11f, back + 11f, headX, headY - 8f)
            cubicTo(headX + 5f + 16f * look, -5f - 14f * look, 24f, -1f - 19f * reach, 6f, -1f - 20f * reach)
            quadraticTo(hip + 18f, -4f - 12f * reach, hip + 1f, -1f - 14f * reach)
            quadraticTo(hip - 32f, -1f - 12f * reach, hip - 32f, -20f)
        }
        val paw = -5f - 6f * reach - 7f * stride
        shape(fur) {
            moveTo(6f, -26f)
            quadraticTo(24f, paw - 8f, foot - 6f, paw - 5f)
            cubicTo(foot + 1f, paw - 5f, foot + 4f, paw + 4f, foot - 2f, paw + 5f)
            quadraticTo(15f, paw + 6f + 2f * stride, 0f, -3f - 16f * reach)
            close()
        }
        val tip = hip - 12f - leg
        val heel = -3f * reach - 6f * stride
        shape(fur) {
            moveTo(hip + 6f, -23f)
            quadraticTo(hip - 18f, -19f, tip, -11f + heel)
            cubicTo(tip - 10f, -8f + heel, tip - 8f, -1f + heel, tip, -1f + heel)
            quadraticTo(hip + 16f, -5f * reach, hip + 14f, -16f)
            close()
        }
        val thigh = hip + 30f - 22f * reach
        shape(fur) {
            moveTo(hip - 32f, -20f)
            cubicTo(hip - 28f, -52f, hip + 23f, -42f, hip + 19f, -10f - 15f * reach)
            quadraticTo(thigh + 8f, -10f - 4f * reach, thigh + 6f, -13f * reach)
            quadraticTo(thigh, 1f - 15f * reach, hip - 10f, -11f * reach)
            quadraticTo(hip - 32f, -8f * reach, hip - 32f, -20f)
        }
        shape(light) {
            moveTo(hip - 19f, -33f)
            cubicTo(hip + 1f, -47f, hip + 29f, -31f, hip + 16f, -11f - 8f * reach)
            cubicTo(hip + 20f, -31f, hip - 1f, -41f, hip - 19f, -33f)
        }
        translate(headX, headY) {
            val flick = sin(time * 4f * PI.toFloat()) * settle
            rotate((-8f + 4f * settle) * look + 7f * stride, Offset.Zero) {
                ear(7f, -43f + 63f * look - 15f * sprint + 10f * flick - 8f * stride, shade, light)
                ear(-8f, -61f + 38f * look - 10f * sprint - 7f * flick - 6f * stride, fur, light)
                face(fur, paper, look, sprint, (1f - 22f * abs(time - .62f)).coerceAtLeast(0f))
            }
        }
    }
}

private fun DrawScope.ear(x: Float, angle: Float, fur: Color, inside: Color) {
    translate(x, -10f) {
        rotate(angle, Offset.Zero) {
            shape(fur) {
                moveTo(-6f, 3f)
                cubicTo(-17f, -24f, -10f, -57f, -1f, -67f)
                cubicTo(9f, -66f, 17f, -25f, 5f, 3f)
                close()
            }
            shape(inside) {
                moveTo(-2f, -7f)
                quadraticTo(-8f, -32f, 0f, -56f)
                quadraticTo(6f, -31f, -2f, -7f)
            }
        }
    }
}

private fun DrawScope.face(fur: Color, paper: Color, look: Float, sprint: Float, blink: Float) {
    val muzzle = 30f - 5f * look
    shape(fur) {
        moveTo(-25f, 4f)
        cubicTo(-25f, -30f, 12f, -32f, 22f, -9f)
        quadraticTo(muzzle, 1f, muzzle, 6f)
        cubicTo(muzzle, 18f, 12f, 20f, 0f, 20f)
        cubicTo(-13f, 20f, -25f, 17f, -25f, 4f)
    }
    shape(paper.copy(alpha = .86f)) {
        moveTo(-17f, 11f)
        quadraticTo(-9f, 19f, 4f, 20f)
        quadraticTo(-14f, 22f, -17f, 11f)
    }
    val open = ((look - .36f) * 2.5f).coerceIn(0f, 1f)
    val eyeX = 10f - 22f * look
    val eyeHeight = 4.2f - 3.3f * blink
    if (open > 0f) oval(paper, eyeX, -2f, 3.1f * open, eyeHeight * open)
    if (look > .5f) {
        val turn = (look - .5f) * 2f
        oval(paper, 22f - 10f * turn, -2f, 3.1f * turn, eyeHeight * turn)
        val ray = fur.copy(alpha = turn)
        drawLine(ray, Offset(34f, -16f), Offset(41f, -23f), 3f, StrokeCap.Round)
        drawLine(ray, Offset(37f, -8f), Offset(47f, -9f), 3f, StrokeCap.Round)
    }
    if (open < 1f) {
        val lid = 1f - open
        val eye = Path().apply {
            moveTo(eyeX - 5f * lid, -2f - 5f * sprint * lid)
            quadraticTo(eyeX + 7f * sprint * lid, -2f + 7f * (1f - sprint) * lid,
                eyeX + (6f - 11f * sprint) * lid, -2f + 5f * sprint * lid)
        }
        drawPath(eye, paper, style = Stroke(3.4f, cap = StrokeCap.Round))
    }
    translate((muzzle - 3f) * (1f - look), 6f) {
        shape(paper) {
            moveTo(-3f, -1f)
            quadraticTo(0f, -3f, 3f, -1f)
            quadraticTo(0f, 6f, -3f, -1f)
        }
    }
}
