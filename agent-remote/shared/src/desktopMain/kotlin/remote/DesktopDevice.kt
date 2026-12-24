package remote

import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.awt.FileDialog
import java.awt.Frame
import java.nio.file.Files
import java.util.prefs.Preferences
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
    private val credential = File(System.getProperty("user.home"), ".agent-remote/client")
    private val format = AudioFormat(16000f, 16, 1, true, false)
    private var line: TargetDataLine? = null
    private var worker: Thread? = null
    @Volatile private var peak = 0f
    private var buffer = ByteArrayOutputStream()
    private val settings = Preferences.userRoot().node("com/sanogueralorenzo/agentremote")

    override val reduceMotion by lazy {
        if (System.getProperty("os.name").startsWith("Mac")) {
            runCatching {
                val command = ProcessBuilder("/usr/bin/defaults", "read", "com.apple.universalaccess", "reduceMotion")
                command.redirectError(ProcessBuilder.Redirect.DISCARD).start().inputStream.bufferedReader().use {
                    it.readLine() == "1"
                }
            }.getOrDefault(false)
        } else java.awt.Toolkit.getDefaultToolkit().getDesktopProperty("win.animation.enabled") == false
    }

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

    override var recentHours: Int
        get() = settings.getInt("recentHours", 0)
        set(value) { settings.putInt("recentHours", value) }

    override fun load() = if (credential.exists()) credential.readText() else ""
    override fun save(value: String) {
        if (value.isEmpty()) credential.delete()
        else {
            credential.parentFile.mkdirs()
            credential.createNewFile()
            credential.setReadable(false, false)
            credential.setWritable(false, false)
            credential.setReadable(true, true)
            credential.setWritable(true, true)
            credential.writeText(value)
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
