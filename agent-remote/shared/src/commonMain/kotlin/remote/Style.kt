package remote

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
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
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.text.style.LineBreak
import org.jetbrains.compose.resources.Font
import remote.resources.Res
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
    Brand("Agent Remote"), New("New session"), Back("Back"), Earlier("Previous turn"), Later("Next turn"),
    Send("Send"), Mic("Dictate"), Stop("Stop"), Close("Cancel"), Edit("Rename session"),
    Refresh("Refresh"), Search("Search"), Settings("Connection settings"), Check("Finish dictation")
}

@Composable
fun Glyph(icon: Symbol, color: Color = colors.onSurface, size: Int = 22) {
    Canvas(Modifier.size(size.dp)) {
        val u = this.size.width / 24f
        val stroke = Stroke(1.75f * u, cap = StrokeCap.Round)
        fun line(x: Int, y: Int, a: Int, b: Int, w: Float = 1.8f) =
            drawLine(color, Offset(x*u, y*u), Offset(a*u, b*u), w*u, StrokeCap.Round)
        when (icon) {
            Symbol.Brand -> { line(2,14,8,4,3.6f); line(7,20,18,2,3.6f); line(16,21,22,11,3.6f) }
            Symbol.New -> { line(5,12,19,12); line(12,5,12,19) }
            Symbol.Back -> { line(4,12,20,12); line(4,12,11,5); line(4,12,11,19) }
            Symbol.Earlier -> { line(15,6,9,12); line(9,12,15,18) }
            Symbol.Later -> { line(9,6,15,12); line(15,12,9,18) }
            Symbol.Send -> { line(12,20,12,4); line(5,11,12,4); line(12,4,19,11) }
            Symbol.Close -> { line(6,6,18,18); line(6,18,18,6) }
            Symbol.Stop -> drawRoundRect(color, Offset(5*u,5*u), Size(14*u,14*u), CornerRadius(2*u))
            Symbol.Mic -> {
                drawRoundRect(color, Offset(9*u,2*u), Size(6*u,12*u), CornerRadius(3*u), style = stroke)
                drawArc(color, 0f, 180f, false, Offset(5*u,4*u), Size(14*u,14*u), style = stroke)
                line(12,18,12,22)
            }
            Symbol.Edit -> { line(5,15,16,4); line(16,4,20,8); line(20,8,9,19); line(9,19,4,20); line(4,20,5,15); line(13,7,17,11) }
            Symbol.Search -> { drawCircle(color, 6.7f*u, Offset(10*u,10*u), style = stroke); line(15,15,21,21) }
            Symbol.Refresh -> { drawArc(color, 0f, 305f, false, Offset(4*u,4*u), Size(16*u,16*u), style = stroke); line(17,2,17,6); line(17,6,13,6) }
            Symbol.Settings -> repeat(3) { drawCircle(color, 1.65f*u, Offset((6+it*6)*u,12*u)) }
            Symbol.Check -> { line(4,12,10,18); line(10,18,20,6) }
        }
    }
}

@Composable
fun Action(icon: Symbol, enabled: Boolean = true, filled: Boolean = false, onClick: () -> Unit) {
    val tint = if (filled) colors.surface else colors.onSurface
    val alpha = if (enabled) 1f else .32f
    Box(Modifier.size(46.dp).clip(CircleShape).semantics { contentDescription = icon.label }
        .clickable(enabled = enabled, onClick = onClick), contentAlignment = Alignment.Center) {
        Box(Modifier.size(39.dp).background(if (filled) colors.onSurface.copy(alpha) else Color.Transparent, CircleShape),
            contentAlignment = Alignment.Center) { Glyph(icon, tint.copy(if (filled) 1f else alpha)) }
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

@Composable
fun Heading(text: String, large: Boolean = false) {
    val size = if (large) 42 else 34
    Text(text, fontSize = size.sp, lineHeight = (size+5).sp, fontFamily = FontFamily(Font(Res.font.source_serif)), style = TextStyle(lineBreak = LineBreak.Heading),
        letterSpacing = (-.95).sp, color = colors.onSurface)
}

@Composable
fun Field(field: TextFieldState, hint: String) {
    BasicTextField(state = field, lineLimits = androidx.compose.foundation.text.input.TextFieldLineLimits.SingleLine, textStyle = TextStyle(color = colors.onSurface, fontSize = 16.sp),
        modifier = Modifier.fillMaxWidth().border(1.dp, colors.outlineVariant, RoundedCornerShape(15.dp))
            .semantics { contentDescription = hint }.padding(horizontal = 16.dp, vertical = 15.dp),
        cursorBrush = SolidColor(colors.primary), decorator = { inner ->
            if (field.text.isEmpty()) Text(hint, color = colors.onSurfaceVariant, fontSize = 15.sp)
            inner()
        })
}

fun String.displayName() = when (this) {
    "codex" -> "Codex"
    "claude" -> "Claude Code"
    else -> this
}
