package remote

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.LineBreak
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import org.jetbrains.compose.resources.Font
import org.jetbrains.compose.resources.painterResource
import remote.resources.Res
import remote.resources.chatgpt
import remote.resources.source_serif

val colors @Composable get() = MaterialTheme.colorScheme

@Composable
fun Theme(content: @Composable () -> Unit) {
    val palette = if (isSystemInDarkTheme()) darkColorScheme(
        surface = Color(0xFF1D1D1A), surfaceVariant = Color(0xFF252521), secondaryContainer = Color(0xFF34342E),
        onSurface = Color(0xFFF5F2E9), onSurfaceVariant = Color(0xFFB6B4A9), outlineVariant = Color(0xFF3C3C36),
        primary = Color(0xFFFF8969), secondary = Color(0xFF85CDAE)
    ) else lightColorScheme(
        surface = Color(0xFFFFFEFA), surfaceVariant = Color(0xFFF6F5EF), secondaryContainer = Color(0xFFEDEBE3),
        onSurface = Color(0xFF25251F), onSurfaceVariant = Color(0xFF6C6B61), outlineVariant = Color(0xFFE6E4DB),
        primary = Color(0xFFC84324), secondary = Color(0xFF297B5C)
    )
    MaterialTheme(colorScheme = palette, content = content)
}

enum class Symbol(val label: String) {
    Back("Back"), Expand("Show all"), Collapse("Show fewer"), Work("Work"), Working("Working"),
    Claude("Claude Code"), Goal("Goal"), Delete("Delete queued message"),
    Send("Send"), Mic("Dictate"), Stop("Stop"), Close("Cancel"),
    Settings("Connection settings"), Keyboard("Write"), New("New conversation or attachment"),
    Folder("Project"), Next("Open"), Camera("Camera"), Video("Video"), Audio("Audio"), Gallery("Gallery"), Files("Files")
}

@Composable
fun ProviderMark(provider: String, tint: Color = colors.onSurface) {
    if (provider.startsWith("claude")) Glyph(Symbol.Claude, colors.primary, 17)
    else Icon(painterResource(Res.drawable.chatgpt), contentDescription = null,
        modifier = Modifier.size(17.dp).requiredSize(34.dp), tint = tint)
}

@Composable
fun Glyph(icon: Symbol, color: Color = colors.onSurface, size: Int = 22) {
    Canvas(Modifier.size(size.dp)) {
        val u = this.size.width / 24f
        val stroke = Stroke(1.75f * u, cap = StrokeCap.Round)
        fun line(x: Int, y: Int, a: Int, b: Int, w: Float = 1.8f) =
            drawLine(color, Offset(x*u, y*u), Offset(a*u, b*u), w*u, StrokeCap.Round)
        when (icon) {
            Symbol.Back -> { line(4,12,20,12); line(4,12,11,5); line(4,12,11,19) }
            Symbol.Expand -> { line(6,9,12,15); line(12,15,18,9) }
            Symbol.Collapse -> { line(6,15,12,9); line(12,9,18,15) }
            Symbol.Goal -> {
                drawCircle(color, 9*u, style = stroke)
                drawCircle(color, 5*u, style = stroke)
                drawCircle(color, 1.5f*u)
            }
            Symbol.Delete -> {
                line(4,6,20,6)
                line(9,3,15,3)
                line(6,6,7,21)
                line(18,6,17,21)
                line(7,21,17,21)
                line(10,10,10,17)
                line(14,10,14,17)
            }
            Symbol.Working -> {
                drawCircle(color, 9*u, style = stroke)
                line(12,6,12,12)
                line(12,12,16,14)
            }
            Symbol.Work -> {
                drawRoundRect(color, Offset(9*u,3*u), Size(6*u,5*u), CornerRadius(u), style = stroke)
                drawRoundRect(color, Offset(2*u,8*u), Size(20*u,13*u), CornerRadius(3*u), style = stroke)
                line(2,14,22,14)
            }
            Symbol.Claude -> repeat(6) { rotate(it * 30f) { line(12,2,12,22,2.3f) } }
            Symbol.Send -> { line(12,20,12,4); line(5,11,12,4); line(12,4,19,11) }
            Symbol.Close -> { line(6,6,18,18); line(6,18,18,6) }
            Symbol.New -> { line(4,12,20,12); line(12,4,12,20) }
            Symbol.Stop -> drawRoundRect(color, Offset(5*u,5*u), Size(14*u,14*u), CornerRadius(2*u))
            Symbol.Mic -> {
                drawRoundRect(color, Offset(9*u,2*u), Size(6*u,12*u), CornerRadius(3*u), style = stroke)
                drawArc(color, 0f, 180f, false, Offset(5*u,4*u), Size(14*u,14*u), style = stroke)
                line(12,18,12,22)
            }
            Symbol.Folder -> {
                line(2,7,2,19); line(2,19,22,19); line(22,19,22,7); line(22,7,11,7)
                line(11,7,9,5); line(9,5,2,5); line(2,5,2,7)
            }
            Symbol.Next -> { line(9,6,15,12); line(15,12,9,18) }
            Symbol.Camera -> {
                drawRoundRect(color, Offset(2*u,6*u), Size(20*u,14*u), CornerRadius(3*u), style = stroke)
                line(9,4,15,4)
                drawCircle(color, 4*u, Offset(12*u,13*u), style = stroke)
            }
            Symbol.Video -> {
                drawRoundRect(color, Offset(2*u,5*u), Size(14*u,14*u), CornerRadius(3*u), style = stroke)
                line(16,10,22,6); line(22,6,22,18); line(22,18,16,14)
            }
            Symbol.Audio -> {
                line(4,10,4,14); line(8,6,8,18); line(12,3,12,21); line(16,8,16,16); line(20,10,20,14)
            }
            Symbol.Gallery -> {
                drawRoundRect(color, Offset(3*u,3*u), Size(18*u,18*u), CornerRadius(3*u), style = stroke)
                drawCircle(color, 1.7f*u, Offset(8*u,8*u))
                line(3,17,9,11); line(9,11,14,16); line(14,16,17,13); line(17,13,21,17)
            }
            Symbol.Files -> {
                line(5,3,14,3); line(14,3,19,8); line(14,3,14,8); line(14,8,19,8)
                line(19,8,19,21); line(19,21,5,21); line(5,21,5,3)
                line(9,12,15,12); line(9,16,13,16)
            }
            Symbol.Settings -> repeat(3) { drawCircle(color, 1.65f*u, Offset((6+it*6)*u,12*u)) }
            Symbol.Keyboard -> {
                drawRoundRect(color, Offset(2*u,5*u), Size(20*u,14*u), CornerRadius(2*u), style = stroke)
                repeat(2) { y -> repeat(5) { x -> drawCircle(color, .89f*u, Offset((6+x*3)*u,(9+y*3)*u)) } }
                line(8,15,16,15)
            }
        }
    }
}

@Composable
fun Action(icon: Symbol, enabled: Boolean = true, label: String = icon.label, onClick: () -> Unit) {
    Box(Modifier.size(48.dp).clip(CircleShape).semantics { contentDescription = label }
        .clickable(enabled = enabled, onClick = onClick), contentAlignment = Alignment.Center) {
        Glyph(icon, colors.onSurface.copy(if (enabled) 1f else .32f))
    }
}

@Composable
fun Pill(label: String, active: Boolean = false, enabled: Boolean = true, click: () -> Unit) {
    Box(Modifier.heightIn(min = 44.dp).clip(CircleShape)
        .background(if (active) colors.onSurface else colors.surfaceVariant)
        .clickable(enabled = enabled, onClick = click).padding(horizontal = 19.dp, vertical = 10.dp), contentAlignment = Alignment.Center) {
        Text(label, color = (if (active) colors.surface else colors.onSurface).copy(if (enabled) 1f else .5f),
            fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
    }
}

@Composable
fun Eyebrow(text: String, color: Color = colors.onSurfaceVariant) {
    Text(text.uppercase(), color = color, fontSize = 11.sp, letterSpacing = 1.4.sp, fontWeight = FontWeight.Bold)
}

val serif @Composable get() = FontFamily(Font(Res.font.source_serif))

@Composable
fun Heading(text: String, large: Boolean = false) {
    val size = if (large) 42 else 34
    Text(text, fontSize = size.sp, lineHeight = (size+5).sp, fontFamily = serif, style = TextStyle(lineBreak = LineBreak.Heading),
        letterSpacing = (-.95).sp, color = colors.onSurface)
}

fun String.displayName() = if (this == "claude") "Claude Code" else
    split('-', '_').joinToString(" ") { it.replaceFirstChar(Char::uppercaseChar) }
