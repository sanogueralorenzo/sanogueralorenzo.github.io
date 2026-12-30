package com.sanogueralorenzo.voice.dictation

import android.content.Context
import android.media.MediaRecorder
import android.os.Handler
import android.os.HandlerThread
import java.io.File
import java.io.FileDescriptor
import java.io.RandomAccessFile
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.android.asCoroutineDispatcher
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext

internal suspend fun record(context: Context, finish: CompletableDeferred<Unit>): ByteArray =
    withContext(Dispatchers.IO) {
        val thread = HandlerThread("Voice recorder").apply { start() }
        try {
            withContext(Handler(thread.looper).asCoroutineDispatcher()) {
                val file = File.createTempFile("dictation-", ".m4a", context.cacheDir)
                RandomAccessFile(file, "rw").use { audio ->
                    check(file.delete())
                    capture(context, audio.fd, finish)
                    ensureActive()
                    audio.seek(0)
                    ByteArray(audio.length().toInt()).also(audio::readFully)
                }
            }
        } finally {
            thread.quitSafely()
        }
    }

private suspend fun capture(context: Context, output: FileDescriptor, finish: CompletableDeferred<Unit>) {
    val recorder = MediaRecorder(context)
    try {
        recorder.setAudioSource(MediaRecorder.AudioSource.MIC)
        recorder.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4)
        recorder.setAudioEncoder(MediaRecorder.AudioEncoder.AAC)
        recorder.setAudioSamplingRate(24000)
        recorder.setAudioEncodingBitRate(48000)
        recorder.setAudioChannels(1)
        recorder.setOutputFile(output)
        recorder.setMaxDuration(600_000)
        recorder.setOnInfoListener { _, what, _ ->
            if (what == MediaRecorder.MEDIA_RECORDER_INFO_MAX_DURATION_REACHED) finish.complete(Unit)
        }
        recorder.setOnErrorListener { _, _, _ ->
            finish.completeExceptionally(DictationError("Recording interrupted."))
        }
        recorder.prepare()
        currentCoroutineContext().ensureActive()
        recorder.start()
        finish.await()
        currentCoroutineContext().ensureActive()
        recorder.stop()
    } finally {
        recorder.release()
    }
}
