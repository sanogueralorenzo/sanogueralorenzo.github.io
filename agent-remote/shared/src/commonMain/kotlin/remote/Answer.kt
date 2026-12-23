package remote

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.sp

private val inline = Regex("""\*\*(.+?)\*\*|`([^`]+)`""")

@Composable
fun Answer(value: String) {
    val tint = colors.surfaceVariant
    val text = remember(value, tint) {
        buildAnnotatedString {
            var code = false
            val mono = SpanStyle(fontFamily = FontFamily.Monospace, fontSize = 14.sp, background = tint)
            for (line in value.lineSequence()) {
                if (line.startsWith("```")) {
                    code = !code
                    continue
                }
                if (length > 0) append('\n')
                if (code) withStyle(mono) { append(line) }
                else if (line.startsWith("#")) {
                    withStyle(SpanStyle(fontWeight = FontWeight.Bold, fontSize = 19.sp)) { append(line.trimStart('#', ' ')) }
                } else {
                    val body = if (line.startsWith("- ")) "•  " + line.drop(2) else line
                    var from = 0
                    for (match in inline.findAll(body)) {
                        append(body.substring(from, match.range.first))
                        val bold = match.groups[1]?.value
                        withStyle(if (bold == null) mono else SpanStyle(fontWeight = FontWeight.Bold)) {
                            append(bold ?: match.groupValues[2])
                        }
                        from = match.range.last + 1
                    }
                    append(body.substring(from))
                }
            }
        }
    }
    Text(text, color = colors.onSurface, fontSize = 17.sp, lineHeight = 27.sp, letterSpacing = (-.12).sp)
}
