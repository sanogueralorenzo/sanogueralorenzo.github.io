package remote.conversation

import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.platform.UriHandler
import androidx.compose.ui.text.LinkAnnotation
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextLinkStyles
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withLink
import androidx.compose.ui.unit.sp
import com.mikepenz.markdown.compose.MarkdownSuccess
import com.mikepenz.markdown.m3.Markdown
import com.mikepenz.markdown.m3.markdownColor
import com.mikepenz.markdown.m3.markdownTypography
import com.mikepenz.markdown.model.ReferenceLinkHandlerImpl
import com.mikepenz.markdown.model.State
import com.mikepenz.markdown.model.markdownAnnotator
import com.mikepenz.markdown.model.markdownAnnotatorConfig
import com.mikepenz.markdown.model.rememberMarkdownState
import com.mikepenz.markdown.utils.resolveImageAlt
import com.mikepenz.markdown.utils.resolveImageLink
import org.intellij.markdown.MarkdownElementTypes
import org.intellij.markdown.ast.getTextInNode
import remote.colors

@Composable
internal fun Answer(value: String, busy: Boolean, wide: Boolean) {
    val body = TextStyle(fontSize = 17.sp, lineHeight = 27.sp, letterSpacing = (-.12).sp)
    val heading = body.copy(fontSize = 19.sp, fontWeight = FontWeight.Bold)
    val code = body.copy(fontFamily = FontFamily.Monospace, fontSize = 14.sp, lineHeight = 21.sp)
    val link = TextLinkStyles(SpanStyle(color = colors.primary))
    val references = remember { ReferenceLinkHandlerImpl() }
    val handler = LocalUriHandler.current
    val webLinks = remember(handler) {
        object : UriHandler {
            override fun openUri(uri: String) {
                if (uri.isWebLink()) handler.openUri(uri)
            }
        }
    }
    CompositionLocalProvider(LocalUriHandler provides webLinks) {
        Markdown(
            markdownState = rememberMarkdownState(value, retainState = true, referenceLinkHandler = references),
            annotator = markdownAnnotator(markdownAnnotatorConfig(eolAsNewLine = true)) { content, node ->
                when {
                    node.parent?.type == MarkdownElementTypes.CODE_SPAN -> append(node.getTextInNode(content))
                    node.type == MarkdownElementTypes.IMAGE -> {
                        val url = node.resolveImageLink(content, references)
                        val label = node.resolveImageAlt(content) ?: url ?: "Image"
                        if (url != null && url.isWebLink()) withLink(LinkAnnotation.Url(url, link)) { append(label) }
                        else append(label)
                    }
                    else -> return@markdownAnnotator false
                }
                true
            },
            modifier = Modifier.fillMaxWidth(),
            colors = markdownColor(text = colors.onSurface, codeBackground = colors.surfaceVariant),
            typography = markdownTypography(
                h1 = heading.copy(fontSize = 23.sp, lineHeight = 30.sp), h2 = heading, h3 = heading,
                h4 = heading, h5 = heading, h6 = heading,
                text = body, paragraph = body, list = body, ordered = body, bullet = body,
                code = code, inlineCode = code, table = body.copy(fontSize = 15.sp, lineHeight = 22.sp),
                textLink = link
            ),
            success = { state, components, modifier ->
                if (!busy && state.isShortReply()) Text(state.content, fontFamily = remote.serif,
                    fontSize = if (wide) 28.sp else 25.sp, lineHeight = if (wide) 34.sp else 31.sp)
                else MarkdownSuccess(state, components, modifier)
            },
            error = { Text(value, color = colors.onSurface, style = body) }
        )
    }
}

private fun String.isWebLink() = startsWith("https://", true) || startsWith("http://", true)

private fun State.Success.isShortReply(): Boolean {
    if (content.length >= 120 || content.any { it in "/#\n" }) return false
    val paragraph = node.children.singleOrNull() ?: return false
    return paragraph.type == MarkdownElementTypes.PARAGRAPH && paragraph.children.all { it.children.isEmpty() }
}
