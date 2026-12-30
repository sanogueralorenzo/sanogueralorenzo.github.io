package com.sanogueralorenzo.voice.network

import android.net.TrafficStats
import java.io.IOException
import java.util.concurrent.TimeUnit
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException
import kotlinx.coroutines.suspendCancellableCoroutine
import okhttp3.Call
import okhttp3.Callback
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response

internal class HttpError(val status: Int) : IOException()

internal fun <T> withVoiceTrafficTag(block: () -> T): T {
    val previous = TrafficStats.getThreadStatsTag()
    TrafficStats.setThreadStatsTag(1)
    return try {
        block()
    } finally {
        if (previous == -1) TrafficStats.clearThreadStatsTag() else TrafficStats.setThreadStatsTag(previous)
    }
}

internal object Http {
    private val client = OkHttpClient.Builder()
        .addInterceptor { chain -> withVoiceTrafficTag { chain.proceed(chain.request()) } }
        .followRedirects(false)
        .retryOnConnectionFailure(false)
        .callTimeout(60, TimeUnit.SECONDS)
        .readTimeout(45, TimeUnit.SECONDS)
        .build()

    suspend fun <T> request(request: Request, read: (Response) -> T): T =
        suspendCancellableCoroutine { continuation ->
            val call = client.newCall(request)
            continuation.invokeOnCancellation { call.cancel() }
            call.enqueue(object : Callback {
                override fun onFailure(call: Call, e: IOException) {
                    continuation.resumeWithException(e)
                }

                override fun onResponse(call: Call, response: Response) {
                    try {
                        val result = response.use {
                            if (!it.isSuccessful) throw HttpError(it.code)
                            read(it)
                        }
                        continuation.resume(result)
                    } catch (error: Exception) {
                        continuation.resumeWithException(error)
                    }
                }
            })
        }
}
