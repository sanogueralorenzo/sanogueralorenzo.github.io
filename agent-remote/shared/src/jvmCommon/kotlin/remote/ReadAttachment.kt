package remote

import java.io.ByteArrayOutputStream
import java.io.InputStream
import kotlin.io.encoding.Base64

fun InputStream.readAttachment(name: String, type: String = ""): SharedContent {
    val bytes = ByteArrayOutputStream()
    val buffer = ByteArray(65536)
    while (true) {
        val size = read(buffer)
        if (size < 0) break
        require(bytes.size() + size <= AttachmentLimit) { "Choose a file up to 6 MB." }
        bytes.write(buffer, 0, size)
    }
    return attachment(name, type, Base64.encode(bytes.toByteArray()))
}
