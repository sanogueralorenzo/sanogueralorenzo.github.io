package remote

import java.io.ByteArrayOutputStream
import java.io.InputStream
import kotlin.io.encoding.Base64

fun InputStream.readAttachment(name: String, type: String = ""): SharedContent {
    val contentType = attachmentType(name, type)
    val limit = contentType.attachmentLimit()
    val bytes = ByteArrayOutputStream()
    val buffer = ByteArray(65536)
    while (true) {
        val size = read(buffer)
        if (size < 0) break
        require(bytes.size() + size <= limit) { "Choose a file up to ${limit / 1024 / 1024} MB." }
        bytes.write(buffer, 0, size)
    }
    require(bytes.size() > 0) { "The file is empty." }
    return SharedContent(name, contentType, Base64.encode(bytes.toByteArray()))
}
