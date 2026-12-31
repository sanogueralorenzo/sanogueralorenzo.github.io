package com.sanogueralorenzo.voice.dictation

import com.sanogueralorenzo.voice.account.Authorization
import com.sanogueralorenzo.voice.account.ChatGptAccount
import com.sanogueralorenzo.voice.account.ORIGINATOR
import com.sanogueralorenzo.voice.network.HttpError
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlin.coroutines.resume
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext
import org.json.JSONObject

internal class DictationError(val reason: String) : Exception()

internal object NativeVoice {
    init { System.loadLibrary("voice") }
    private external fun request(): Long
    private external fun cancel(request: Long)
    private external fun release(request: Long)
    private external fun transcribe(request: Long, audio: ByteArray, token: String, workspace: String, originator: String, shorten: Boolean): ByteArray

    suspend fun send(audio: ByteArray, auth: Authorization, shorten: Boolean): ByteArray =
        suspendCancellableCoroutine { continuation ->
            val lock = Any()
            var handle = request()
            continuation.invokeOnCancellation {
                synchronized(lock) { if (handle != 0L) cancel(handle) }
            }
            try {
                continuation.resume(transcribe(handle, audio, auth.token, auth.workspace, ORIGINATOR, shorten))
            } finally {
                synchronized(lock) {
                    release(handle)
                    handle = 0L
                }
            }
        }
}

@Inject
@SingleIn(AppScope::class)
class VoiceApi(private val account: ChatGptAccount, private val history: Transcripts) {
    suspend fun transcribe(audio: ByteArray, shorten: Boolean): String = try {
        recognize(audio, shorten)
    } finally {
        audio.fill(0)
    }

    private suspend fun recognize(audio: ByteArray, shorten: Boolean): String = withContext(Dispatchers.IO) {
        suspend fun send(auth: Authorization): JSONObject {
            ensureActive()
            val bytes = NativeVoice.send(audio, auth, shorten)
            ensureActive()
            return JSONObject(bytes.decodeToString())
        }
        val auth = account.authorization()
        val first = send(auth)
        val result = if (first.optInt("status") == 401) send(account.authorization(rejected = auth)) else first
        val status = result.optInt("status")
        if (status != 0) throw HttpError(status)
        if (result.has("error")) throw DictationError(result.getString("error"))
        result.getString("text").also(history::remember)
    }
}
