package remote

import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.serialization.Serializable
import kotlin.coroutines.resume
import kotlin.io.encoding.Base64

enum class Attachment { Camera, Video, Gallery, Files }

@Serializable
data class SharedContent(val name: String, val type: String = "", val data: String = "")

const val MediaLimit = 24 * 1024 * 1024
private const val FileLimit = 6 * 1024 * 1024
private val types = mapOf(
    "png" to "image/png", "jpg" to "image/jpeg", "jpeg" to "image/jpeg", "webp" to "image/webp",
    "pdf" to "application/pdf", "docx" to "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    "txt" to "text/plain", "md" to "text/plain", "csv" to "text/plain", "json" to "text/plain", "log" to "text/plain",
    "mp3" to "audio/mpeg", "m4a" to "audio/mp4", "wav" to "audio/wav", "ogg" to "audio/ogg",
    "aac" to "audio/aac", "flac" to "audio/flac", "opus" to "audio/opus", "weba" to "audio/webm",
    "mp4" to "video/mp4", "mov" to "video/quicktime", "webm" to "video/webm", "m4v" to "video/mp4",
    "3gp" to "video/3gpp", "mkv" to "video/x-matroska"
)

private fun fileType(name: String) = types[name.substringAfterLast('.', "").lowercase()]

internal fun isGalleryItem(name: String): Boolean {
    val type = fileType(name) ?: return false
    return type.startsWith("image/") || type.startsWith("video/")
}

internal fun attachmentType(name: String, mime: String): String {
    val reported = mime.substringBefore(';').lowercase()
    val type = if (reported == "audio/webm") reported else fileType(name) ?: reported
    require(type.startsWith("text/") || type in types.values) { "Choose a supported image, audio, video, PDF, DOCX or text file." }
    return type
}

internal fun String.attachmentLimit() = if (startsWith("audio/") || startsWith("video/")) MediaLimit else FileLimit

internal fun Recording.clip(): SharedContent {
    if (bytes.isEmpty()) throw Problem("No audio recorded. Try again.")
    if (bytes.size > MediaLimit) throw Problem("Record a shorter clip, up to 24 MB.")
    val extension = if (type == "audio/webm") "webm" else
        types.entries.firstOrNull { it.value == type }?.key ?: throw Problem("Unsupported recording format.")
    return SharedContent("Recording.$extension", type, Base64.encode(bytes))
}

internal suspend fun pickAttachmentResult(launch: ((String, String, String) -> Unit) -> Unit): SharedContent? {
    val (name, mime, data) = suspendCancellableCoroutine<Triple<String, String, String>> { task ->
        launch { name, type, data -> if (task.isActive) task.resume(Triple(name, type, data)) }
    }
    if (name.isEmpty()) return null
    require(data.isNotEmpty()) { name }
    val type = attachmentType(name, mime)
    val limit = type.attachmentLimit()
    require(data.length <= limit / 3 * 4) { "Choose a file up to ${limit / 1024 / 1024} MB." }
    return SharedContent(name, type, data)
}
