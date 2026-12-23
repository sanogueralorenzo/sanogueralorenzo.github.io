package remote

import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.serialization.Serializable
import kotlin.coroutines.resume

enum class Attachment { Camera, Photos, Files }

@Serializable
data class SharedContent(val name: String, val type: String = "", val data: String = "")

const val AttachmentLimit = 6 * 1024 * 1024

fun attachment(name: String, mime: String, data: String): SharedContent {
    require(data.isNotEmpty()) { "The file is empty." }
    require(data.length <= AttachmentLimit / 3 * 4) { "Choose a file up to 6 MB." }
    val type = when (name.substringAfterLast('.', "").lowercase()) {
        "png" -> "image/png"
        "jpg", "jpeg" -> "image/jpeg"
        "webp" -> "image/webp"
        "pdf" -> "application/pdf"
        "docx" -> "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
        "txt", "md", "csv", "json", "log" -> "text/plain"
        else -> mime.substringBefore(';').lowercase()
    }
    require(type.startsWith("text/") || type in setOf("image/png", "image/jpeg", "image/webp",
        "application/pdf", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")) {
        "Choose a PNG, JPEG, WebP, PDF, DOCX or text file."
    }
    return SharedContent(name, type, data)
}

internal suspend fun pickAttachmentResult(launch: ((String, String, String) -> Unit) -> Unit): SharedContent? {
    val (name, type, data) = suspendCancellableCoroutine<Triple<String, String, String>> { task ->
        launch { name, type, data -> if (task.isActive) task.resume(Triple(name, type, data)) }
    }
    if (name.isEmpty()) return null
    require(data.isNotEmpty()) { name }
    return attachment(name, type, data)
}
