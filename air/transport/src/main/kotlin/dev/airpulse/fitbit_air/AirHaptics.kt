package dev.airpulse.fitbit_air

import android.os.SystemClock
import com.fitbit.goldengate.bindings.coap.Endpoint
import com.fitbit.goldengate.bindings.coap.data.Method
import com.fitbit.goldengate.bindings.coap.data.OutgoingRequestBuilder
import com.fitbit.goldengate.bindings.coap.data.ok
import io.reactivex.Completable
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
            val body = AirHapticSettings.tap(original)
            burst(body, until).flatMap first@{ delivered ->
                if (!delivered) return@first Single.just(false)
                val acknowledgedAt = SystemClock.elapsedRealtime()
                onDelivered(acknowledgedAt)
                repeatBursts(body, acknowledgedAt, 0).toSingleDefault(true)
            }
        }
    }

    private fun repeatBursts(body: ByteArray, firstBurstAt: Long, index: Int): Completable {
        val offset = pattern.repeatOffsetsMillis.getOrNull(index) ?: return Completable.complete()
        val delay = firstBurstAt + offset - SystemClock.elapsedRealtime()
        if (delay <= 0 || !allowed()) return Completable.complete()
        return Single.timer(delay, TimeUnit.MILLISECONDS).flatMap {
            burst(body, SystemClock.elapsedRealtime() + BURST_MILLIS)
        }.flatMapCompletable { delivered ->
            if (delivered) repeatBursts(body, firstBurstAt, index + 1) else Completable.complete()
        }
    }

    private fun burst(body: ByteArray, until: Long): Single<Boolean> {
        fun ringing() = SystemClock.elapsedRealtime() < until && allowed()
        fun pulse(remaining: Int): Single<Boolean> = Single.defer {
            if (!ringing()) return@defer Single.just(false)
            postSettings(body).onErrorReturnItem(false).flatMap { acknowledged ->
                when {
                    !acknowledged -> Single.just(false)
                    remaining == 1 -> Single.just(true)
                    !ringing() -> Single.just(false)
                    else -> Single.timer(pattern.gapMillis, TimeUnit.MILLISECONDS).flatMap { pulse(remaining - 1) }
                }
            }
        }
        return pulse(pattern.pulses)
    }

    private fun readIntensity(): Single<Int> {
        val request = OutgoingRequestBuilder("/settings", Method.PUT)
            .expectSuccess(false).forceNonBlockwise(true)
            .body(byteArrayOf(0x0a, 0x01, 0x01)).build()
        return coap.responseFor(request).timeout(3, TimeUnit.SECONDS).flatMap { response ->
            response.body.asData().map { body ->
                if (!response.responseCode.ok() ||
                    !(body.contentEquals(byteArrayOf(10, 4, 10, 2, 8, 2)) ||
                        body.contentEquals(byteArrayOf(10, 4, 10, 2, 8, 3)))
                ) throw IllegalStateException("Air returned an unsupported haptic setting.")
                body.last().toInt()
            }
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
