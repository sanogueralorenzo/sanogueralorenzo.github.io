package remote

import android.content.Context
import android.content.pm.PackageManager
import android.media.MediaRecorder
import android.os.Build
import java.io.File

class AndroidDevice(
    private val context: Context,
    private val picker: suspend (Attachment) -> SharedContent? = { null },
    private val permission: suspend () -> Boolean
) : Device {
    override val cameraAvailable get() = context.packageManager.hasSystemFeature(PackageManager.FEATURE_CAMERA_ANY)
    override suspend fun pick(source: Attachment) = picker(source)

    private val credential = File(context.noBackupFilesDir, "connection")
    private val audio = File(context.cacheDir, "dictation.m4a")
    private var recorder: MediaRecorder? = null
    private val settings = context.getSharedPreferences("settings", Context.MODE_PRIVATE)

    override var recentHours: Int
        get() = settings.getInt("recentHours", 0)
        set(value) { settings.edit().putInt("recentHours", value).apply() }

    override var openThread: String
        get() = settings.getString("openThread", null).orEmpty()
        set(value) { settings.edit().putString("openThread", value).apply() }

    override fun engine(certificate: String) = transport(certificate)
    override fun load() = if (credential.exists()) credential.readText() else ""
    override fun save(value: String) {
        context.getSharedPreferences("results", Context.MODE_PRIVATE).edit().clear().apply()
        if (value.isEmpty()) credential.delete() else credential.writeText(value)
    }

    @Suppress("DEPRECATION")
    override suspend fun start() {
        if (!permission()) throw Problem("Allow microphone access in Settings to dictate.")
        val mic = if (Build.VERSION.SDK_INT >= 31) MediaRecorder(context) else MediaRecorder()
        recorder = mic
        mic.setAudioSource(MediaRecorder.AudioSource.MIC)
        mic.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4)
        mic.setAudioEncoder(MediaRecorder.AudioEncoder.AAC)
        mic.setAudioSamplingRate(44100)
        mic.setAudioEncodingBitRate(64000)
        mic.setOutputFile(audio.absolutePath)
        mic.prepare()
        mic.start()
    }

    override fun level() = (recorder?.maxAmplitude ?: 0) / 32768f

    override suspend fun finish(): Recording {
        try {
            recorder?.stop()
            return Recording("audio/mp4", audio.readBytes())
        } finally { cancel() }
    }

    override fun cancel() {
        recorder?.release()
        recorder = null
        audio.delete()
    }
}
