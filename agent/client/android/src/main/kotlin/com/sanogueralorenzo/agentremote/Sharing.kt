package com.sanogueralorenzo.agentremote

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.MediaStore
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
import remote.MediaLimit
import remote.SharedContent
import remote.readAttachment
import java.io.File

class AttachmentPicker(private val activity: ComponentActivity) {
    private var result = CompletableDeferred<Uri?>()
    private val photo = File(activity.cacheDir, "camera/photo.jpg")
    private val video = File(activity.cacheDir, "camera/video.mp4")
    private fun uri(file: File) = FileProvider.getUriForFile(activity, activity.packageName + ".camera", file)
    private val camera = activity.registerForActivityResult(ActivityResultContracts.TakePicture()) {
        result.complete(if (it) uri(photo) else null)
    }
    private val record = activity.registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        result.complete(if (it.resultCode == Activity.RESULT_OK) uri(video) else null)
    }
    private val gallery = activity.registerForActivityResult(ActivityResultContracts.PickVisualMedia()) { result.complete(it) }
    private val files = activity.registerForActivityResult(ActivityResultContracts.OpenDocument()) { result.complete(it) }

    suspend fun pick(source: Attachment): SharedContent? {
        result = CompletableDeferred()
        val output = when (source) {
            Attachment.Camera -> photo
            Attachment.Video -> video
            else -> null
        }
        try {
            output?.parentFile?.mkdirs()
            output?.delete()
            when (source) {
                Attachment.Camera -> camera.launch(uri(photo))
                Attachment.Video -> record.launch(Intent(MediaStore.ACTION_VIDEO_CAPTURE)
                    .putExtra(MediaStore.EXTRA_OUTPUT, uri(video))
                    .putExtra(MediaStore.EXTRA_SIZE_LIMIT, MediaLimit.toLong())
                    .addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION or Intent.FLAG_GRANT_READ_URI_PERMISSION))
                Attachment.Gallery -> gallery.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageAndVideo))
                Attachment.Files -> files.launch(arrayOf("image/png", "image/jpeg", "image/webp", "audio/*", "video/*", "text/*",
                    "application/pdf", "application/json", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"))
            }
            return result.await()?.let { activity.readFile(it) }
        } finally {
            output?.delete()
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
