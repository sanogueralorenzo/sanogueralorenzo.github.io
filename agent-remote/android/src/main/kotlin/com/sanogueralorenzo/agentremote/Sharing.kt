package com.sanogueralorenzo.agentremote

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.OpenableColumns
import android.util.Base64
import androidx.core.content.IntentCompat
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import remote.SharedContent
import java.io.ByteArrayOutputStream

private const val limit = 6 * 1024 * 1024

suspend fun Context.readShare(intent: Intent): SharedContent {
    val uri = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java)
    if (uri == null) {
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()?.trim().orEmpty()
        require(text.length in 1..32000) { "Share a link or up to 32,000 characters." }
        return SharedContent(text)
    }
    require(uri.scheme == "content") { "Share a file from a content provider." }
    return withContext(Dispatchers.IO) {
        val name = contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use {
            if (it.moveToFirst()) it.getString(0) else null
        } ?: "Shared file"
        val type = contentResolver.getType(uri) ?: intent.type.orEmpty()
        val bytes = ByteArrayOutputStream()
        requireNotNull(contentResolver.openInputStream(uri)) { "Can’t open this file." }.use { input ->
            val buffer = ByteArray(65536)
            while (true) {
                val size = input.read(buffer)
                if (size < 0) break
                require(bytes.size() + size <= limit) { "Share a file up to 6 MB." }
                bytes.write(buffer, 0, size)
            }
        }
        require(bytes.size() > 0) { "The shared file is empty." }
        SharedContent(name, type, Base64.encodeToString(bytes.toByteArray(), Base64.NO_WRAP))
    }
}
