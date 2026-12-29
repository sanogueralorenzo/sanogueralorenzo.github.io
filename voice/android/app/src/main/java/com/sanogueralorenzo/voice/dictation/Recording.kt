package com.sanogueralorenzo.voice.dictation

import android.content.Context
import android.media.MediaRecorder
import android.os.Build
import java.io.Closeable
import java.io.File
import java.io.RandomAccessFile

internal class Recording private constructor(
    private val recorder: MediaRecorder,
    private val audio: RandomAccessFile
) : Closeable {
    fun finish(): ByteArray = use {
        recorder.stop()
        audio.seek(0)
        ByteArray(audio.length().toInt()).also(audio::readFully)
    }

    override fun close() {
        audio.use { recorder.release() }
    }

    companion object {
        @Suppress("DEPRECATION")
        fun start(context: Context, onFailure: () -> Unit, onLimit: () -> Unit): Recording {
            val recorder = if (Build.VERSION.SDK_INT >= 31) MediaRecorder(context) else MediaRecorder()
            val file = File.createTempFile("dictation-", ".m4a", context.cacheDir)
            val audio = RandomAccessFile(file, "rw")
            val recording = Recording(recorder, audio)
            try {
                check(file.delete())
                with(recorder) {
                    setAudioSource(MediaRecorder.AudioSource.MIC)
                    setOutputFormat(MediaRecorder.OutputFormat.MPEG_4)
                    setAudioEncoder(MediaRecorder.AudioEncoder.AAC)
                    setAudioSamplingRate(24000)
                    setAudioEncodingBitRate(48000)
                    setAudioChannels(1)
                    setOutputFile(audio.fd)
                    setMaxDuration(600_000)
                    setOnInfoListener { _, what, _ ->
                        if (what == MediaRecorder.MEDIA_RECORDER_INFO_MAX_DURATION_REACHED) onLimit()
                    }
                    setOnErrorListener { _, _, _ -> onFailure() }
                    prepare()
                    start()
                }
                return recording
            } catch (error: Exception) {
                recording.close()
                throw error
            }
        }
    }
}
