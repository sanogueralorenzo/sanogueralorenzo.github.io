package com.sanogueralorenzo.agentremote

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.OpenableColumns
import androidx.activity.ComponentActivity
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.content.FileProvider
import androidx.core.content.IntentCompat
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import remote.Attachment
import remote.SharedContent
import remote.readAttachment
import java.io.File

class AttachmentPicker(private val activity: ComponentActivity) {
    private var result = CompletableDeferred<Uri?>()
    private val photo = File(activity.cacheDir, "camera/photo.jpg")
    private val photoUri get() = FileProvider.getUriForFile(activity, activity.packageName + ".camera", photo)
    private val camera = activity.registerForActivityResult(ActivityResultContracts.TakePicture()) {
        result.complete(if (it) photoUri else null)
    }
    private val photos = activity.registerForActivityResult(ActivityResultContracts.PickVisualMedia()) { result.complete(it) }
    private val files = activity.registerForActivityResult(ActivityResultContracts.OpenDocument()) { result.complete(it) }

    suspend fun pick(source: Attachment): SharedContent? {
        result = CompletableDeferred()
        try {
            when (source) {
                Attachment.Camera -> {
                    photo.parentFile?.mkdirs()
                    photo.delete()
                    camera.launch(photoUri)
                }
                Attachment.Photos -> photos.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly))
                Attachment.Files -> files.launch(arrayOf("image/png", "image/jpeg", "image/webp", "text/*",
                    "application/pdf", "application/json", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"))
            }
            return result.await()?.let { activity.readFile(it) }
        } finally {
            if (source == Attachment.Camera) photo.delete()
        }
    }
}

suspend fun Context.readShare(intent: Intent): SharedContent {
    val uri = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java)
    if (uri != null) return readFile(uri, intent.type.orEmpty())
    val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()?.trim().orEmpty()
    require(text.length in 1..32000) { "Share a link or up to 32,000 characters." }
    return SharedContent(text)
}

private suspend fun Context.readFile(uri: Uri, fallback: String = "") = withContext(Dispatchers.IO) {
    require(uri.scheme == "content") { "Share a file from a content provider." }
    val name = contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use {
        if (it.moveToFirst()) it.getString(0) else null
    } ?: "Shared file"
    val type = contentResolver.getType(uri) ?: fallback
    requireNotNull(contentResolver.openInputStream(uri)) { "Can’t open this file." }.use { it.readAttachment(name, type) }
}
