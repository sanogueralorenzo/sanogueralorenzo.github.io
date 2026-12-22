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
        return readIntensity().flatMap { original ->
            pulse(original, pattern.pulses)
        }.doOnSuccess { delivered ->
            if (delivered) onDelivered(SystemClock.elapsedRealtime())
        }
    }

    private fun pulse(current: ByteArray, remaining: Int): Single<Boolean> {
        if (!allowed()) return Single.just(false)
        val next = AirHapticSettings.alternate(current)
        val nextAt = SystemClock.elapsedRealtime() + pattern.gapMillis
        return postSettings(next).onErrorReturnItem(false).flatMap { acknowledged ->
            if (!acknowledged || remaining == 1) return@flatMap Single.just(acknowledged)
            val delay = (nextAt - SystemClock.elapsedRealtime()).coerceAtLeast(0L)
            Single.timer(delay, TimeUnit.MILLISECONDS).flatMap {
                pulse(next, remaining - 1)
            }
        }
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
}
