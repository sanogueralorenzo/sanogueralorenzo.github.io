package dev.airpulse.fitbit_air

import android.os.SystemClock
import com.fitbit.goldengate.bindings.coap.Endpoint
import com.fitbit.goldengate.bindings.coap.data.Method
import com.fitbit.goldengate.bindings.coap.data.OutgoingRequestBuilder
import com.fitbit.goldengate.bindings.coap.data.ok
import io.reactivex.Single
import java.util.concurrent.TimeUnit

internal class AirHaptics(
    private val coap: Endpoint,
    private val pattern: AirLink.Pattern,
    private val allowed: () -> Boolean,
) {
    fun play(onDelivered: (Long) -> Unit): Single<Boolean> {
        val until = SystemClock.elapsedRealtime() + BURST_MILLIS
        return readIntensity().flatMap { original ->
            burst(original, until)
        }.doOnSuccess { delivered ->
            if (delivered) onDelivered(SystemClock.elapsedRealtime())
        }
    }

    private fun burst(original: ByteArray, until: Long): Single<Boolean> {
        fun ringing() = SystemClock.elapsedRealtime() < until && allowed()
        fun pulse(current: ByteArray, remaining: Int): Single<Boolean> = Single.defer {
            if (!ringing()) return@defer Single.just(false)
            val next = AirHapticSettings.alternate(current)
            postSettings(next).onErrorReturnItem(false).flatMap { acknowledged ->
                when {
                    !acknowledged -> Single.just(false)
                    remaining == 1 -> Single.just(true)
                    !ringing() -> Single.just(false)
                    else -> Single.timer(pattern.gapMillis, TimeUnit.MILLISECONDS).flatMap {
                        pulse(next, remaining - 1)
                    }
                }
            }
        }
        return pulse(original, pattern.pulses)
    }

    private fun readIntensity(): Single<ByteArray> {
        val request = OutgoingRequestBuilder("/settings", Method.PUT)
            .expectSuccess(false).forceNonBlockwise(true)
            .body(byteArrayOf(0x0a, 0x01, 0x01)).build()
        return coap.responseFor(request).timeout(3, TimeUnit.SECONDS).flatMap { response ->
            check(response.responseCode.ok()) { "Air rejected the haptic settings request." }
            response.body.asData()
        }
    }

    private fun postSettings(body: ByteArray): Single<Boolean> {
        val request = OutgoingRequestBuilder("/settings", Method.POST)
            .expectSuccess(false).forceNonBlockwise(true).maxResendCount(0)
            .body(body).build()
        return coap.responseFor(request).timeout(3, TimeUnit.SECONDS).map { it.responseCode.ok() }
    }

    private companion object {
        const val BURST_MILLIS = 5_000L
    }
}
