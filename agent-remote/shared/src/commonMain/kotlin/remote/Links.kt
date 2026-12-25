package remote

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.LinkAnnotation
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withLink
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

private val token = Regex("""(```|~~~)[\s\S]*?(?:\1|$)|`[^`\n]*`|\[[^\]\n]+\](?:\([^)\n]+\)|:[^\n]*)|<https?://[^>\s]+>|\bhttps?://[^\s<>`"]+""", RegexOption.IGNORE_CASE)

private fun String.webAddress(): String? {
    if (!startsWith("http", ignoreCase = true)) return null
    val url = trimEnd('.', ',', ';', ':', '!', '?', ']', '}')
    val host = url.substringAfter("://").substringBefore('/').substringBefore('?').substringBefore('#')
    if (host.isBlank() || '@' in host) return null
    return if (url.endsWith(')') && url.count { it == ')' } > url.count { it == '(' }) url.dropLast(1) else url
}

internal fun String.pastedLink() = token.find(this)?.value?.webAddress()

private fun String.label() = substringAfter("://").substringBefore('?').substringBefore('#').trimEnd('/')

fun String.resultPreview() = token.replace(this) { match ->
    match.value.webAddress()?.label() ?: match.value
}

private fun String.separateLinks(): Pair<String, Set<String>> {
    val links = linkedSetOf<String>()
    val body = buildString {
        var from = 0
        for (match in token.findAll(this@separateLinks)) {
            val url = match.value.webAddress() ?: continue
            links.add(url)
            append(this@separateLinks, from, match.range.first)
            from = match.range.first + url.length
            if (lastOrNull() == '(' && this@separateLinks.getOrNull(from) == ')') {
                deleteAt(lastIndex)
                from++
            }
            if (lastOrNull() == ' ' && (this@separateLinks.getOrNull(from) ?: ' ') in " .,!?;:\n") deleteAt(lastIndex)
        }
        append(this@separateLinks, from, this@separateLinks.length)
    }
    return body.trim() to links
}

@Composable
fun Message(value: String, content: @Composable (String) -> Unit) {
    val (body, links) = remember(value) { value.separateLinks() }
    Column {
        if (body.isNotEmpty() && (links.isEmpty() || body.any { it !in ".,!?;:()<> " })) content(body)
        links.forEach { LinkRow(it) }
    }
}

@Composable
fun LinkRow(url: String, enabled: Boolean = true, remove: (() -> Unit)? = null) {
    Row(Modifier.padding(vertical = 5.dp).background(colors.surfaceVariant, RoundedCornerShape(16.dp))
        .padding(start = 14.dp, end = if (remove == null) 14.dp else 0.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Text(buildAnnotatedString {
            withLink(LinkAnnotation.Url(url)) { append("↗  ${url.label()}") }
        }, Modifier.weight(1f, fill = false).padding(vertical = 12.dp), fontSize = 15.sp,
            maxLines = 1, overflow = TextOverflow.Ellipsis, color = colors.primary)
        if (remove != null) Action(Symbol.Close, enabled, onClick = remove)
    }
}
