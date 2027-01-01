package com.sanogueralorenzo.voice.dictation

import android.content.Context
import android.media.MediaRecorder
import android.os.Handler
import android.os.HandlerThread
import android.system.Os
import android.system.OsConstants
import java.io.FileDescriptor
import java.io.FileInputStream
import kotlin.math.sqrt
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.android.asCoroutineDispatcher
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

private const val NOISE_FLOOR = 220

internal suspend fun record(
    context: Context,
    finish: CompletableDeferred<Unit>,
    onReady: () -> Unit,
    onLevel: (Float) -> Unit
): ByteArray =
    withContext(Dispatchers.IO) {
        val thread = HandlerThread("Voice recorder").apply { start() }
        try {
            withContext(Handler(thread.looper).asCoroutineDispatcher()) {
                val audio = Os.memfd_create("dictation", 0)
                try {
                    capture(context, audio, finish, onReady, onLevel)
                    ensureActive()
                    Os.lseek(audio, 0, OsConstants.SEEK_SET)
                    FileInputStream(audio).use { it.readBytes() }
                } finally {
                    Os.close(audio)
                }
            }
        } finally {
            thread.quitSafely()
        }
    }

private suspend fun capture(
    context: Context,
    output: FileDescriptor,
    finish: CompletableDeferred<Unit>,
    onReady: () -> Unit,
    onLevel: (Float) -> Unit
) {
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
        withTimeoutOrNull(3_000) {
            while (recorder.activeRecordingConfiguration?.isClientSilenced != false) delay(10)
        } ?: throw DictationError("Microphone unavailable. Check microphone access and try again.")
        currentCoroutineContext().ensureActive()
        onReady()
        coroutineScope {
            val meter = launch { recorder.monitorLevel(onLevel) }
            finish.await()
            meter.cancel()
        }
        currentCoroutineContext().ensureActive()
        recorder.stop()
    } finally {
        recorder.release()
    }
}

private suspend fun MediaRecorder.monitorLevel(onLevel: (Float) -> Unit) {
    while (currentCoroutineContext().isActive) {
        val peak = try {
            maxAmplitude
        } catch (_: RuntimeException) {
            return
        }
        val amplitude = (peak - NOISE_FLOOR).coerceAtLeast(0)
        onLevel(sqrt(amplitude.toFloat() / (Short.MAX_VALUE - NOISE_FLOOR)))
        delay(40)
    }
}
