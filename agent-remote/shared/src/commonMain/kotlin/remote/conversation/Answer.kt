package remote.conversation

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.text.LinkAnnotation
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextLinkStyles
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withLink
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.sp
import remote.*

private val inline = Regex("""\*\*(.+?)\*\*|`([^`]+)`|\[([^\]]+)]\((https?://[^\s)]+)\)|(https?://[^\s<>]+)""")

@Composable
fun Answer(value: String) {
    val tint = colors.surfaceVariant
    val link = colors.primary
    val text = remember(value, tint, link) {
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
                        val url = match.groups[4]?.value ?: match.groups[5]?.value?.trimEnd('.', ',', ')')
                        when {
                            url != null -> {
                                withLink(LinkAnnotation.Url(url, TextLinkStyles(SpanStyle(color = link)))) {
                                    append(match.groups[3]?.value ?: url)
                                }
                                if (match.groups[5] != null) append(match.value.drop(url.length))
                            }
                            bold != null -> withStyle(SpanStyle(fontWeight = FontWeight.Bold)) { append(bold) }
                            else -> withStyle(mono) { append(match.groupValues[2]) }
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
