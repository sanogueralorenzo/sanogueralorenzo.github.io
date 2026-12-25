package remote

import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.awt.FileDialog
import java.awt.Frame
import java.nio.file.Files
import javax.sound.sampled.AudioFileFormat
import javax.sound.sampled.AudioFormat
import javax.sound.sampled.AudioInputStream
import javax.sound.sampled.AudioSystem
import javax.sound.sampled.TargetDataLine
import kotlin.concurrent.thread
import kotlin.math.abs
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

class DesktopDevice : Device {
    private val credential = File(System.getProperty("user.home"), ".agent/client")
    private val format = AudioFormat(16000f, 16, 1, true, false)
    private var line: TargetDataLine? = null
    private var worker: Thread? = null
    @Volatile private var peak = 0f
    private var buffer = ByteArrayOutputStream()

    override val cameraAvailable = false

    override suspend fun pick(source: Attachment): SharedContent? {
        val dialog = FileDialog(null as Frame?, "Choose a file", FileDialog.LOAD)
        val file = try {
            if (source == Attachment.Gallery) dialog.setFilenameFilter { _, name -> isGalleryItem(name) }
            dialog.isVisible = true
            dialog.files.firstOrNull() ?: return null
        } finally {
            dialog.dispose()
        }
        return withContext(Dispatchers.IO) {
            file.inputStream().use { it.readAttachment(file.name, Files.probeContentType(file.toPath()).orEmpty()) }
        }
    }

    private val saved = File(credential.parentFile, "unsent-draft.txt")
    override var draft: String
        get() = if (saved.isFile) saved.readText() else ""
        set(value) = write(saved, value)

    override fun load() = if (credential.exists()) credential.readText() else ""
    override fun save(value: String) = write(credential, value)

    private fun write(file: File, value: String) {
        if (value.isBlank()) file.delete()
        else {
            file.parentFile.mkdirs()
            val temp = File.createTempFile("agent-", null, file.parentFile)
            try {
                temp.setReadable(false, false)
                temp.setWritable(false, false)
                temp.setReadable(true, true)
                temp.setWritable(true, true)
                temp.writeText(value)
                Files.move(temp.toPath(), file.toPath(), java.nio.file.StandardCopyOption.REPLACE_EXISTING)
            } finally { temp.delete() }
        }
    }

    override fun engine(certificate: String) = transport(certificate)

    override suspend fun start() {
        val input = AudioSystem.getTargetDataLine(format)
        line = input
        input.open(format)
        val capture = ByteArrayOutputStream()
        buffer = capture
        peak = 0f
        input.start()
        worker = thread(isDaemon = true) {
            val chunk = ByteArray(1600)
            while (input.isOpen) {
                val size = input.read(chunk, 0, chunk.size)
                if (size <= 0) break
                var max = 0
                for (i in 1 until size step 2) {
                    val sample = (chunk[i].toInt() shl 8) or (chunk[i - 1].toInt() and 255)
                    max = maxOf(max, abs(sample))
                }
                peak = max / 32768f
                capture.write(chunk, 0, size)
            }
        }
    }

    override fun level() = peak

    override suspend fun finish(): Recording = withContext(Dispatchers.IO) {
        val capture = buffer
        val reader = worker
        cancel()
        reader?.join(1000)
        val data = capture.toByteArray()
        if (data.isEmpty()) throw Problem("No microphone input detected.")
        val out = ByteArrayOutputStream()
        AudioInputStream(ByteArrayInputStream(data), format, data.size.toLong() / format.frameSize).use {
            AudioSystem.write(it, AudioFileFormat.Type.WAVE, out)
        }
        Recording("audio/wav", out.toByteArray())
    }

    override fun cancel() {
        line?.close()
        line = null
        buffer = ByteArrayOutputStream()
    }
}
