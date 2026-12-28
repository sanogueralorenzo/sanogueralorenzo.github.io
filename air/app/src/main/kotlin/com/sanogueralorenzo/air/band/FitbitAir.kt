package com.sanogueralorenzo.air.band

import android.annotation.SuppressLint
import android.bluetooth.BluetoothManager
import android.content.Context
import android.os.PowerManager
import android.os.SystemClock
import dev.airpulse.fitbit_air.FitbitAir as AirClient
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.delay
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

internal enum class BandStatus { Unknown, Paired, NotPaired, BluetoothOff }

internal class Burst(val pulses: Int, val pauseAfterMillis: Long = 0L)

internal enum class BuzzPattern(vararg val bursts: Burst, val deliveryMillis: Long = 10_000L) {
    Alert(Burst(1)),
    Calendar(Burst(2)),
    Call(Burst(3, 3_000L), Burst(2, 2_000L), Burst(1), deliveryMillis = 30_000L),
}

internal class FitbitAir(context: Context) {
    private val bluetooth = context.getSystemService(BluetoothManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    private val client = AirClient(context)
    private val session = Mutex()
    private var warmingForTests = false
    private var warmingForCall = false

    @SuppressLint("MissingPermission")
    fun status(): BandStatus = runCatching {
        val adapter = bluetooth?.adapter?.takeIf { it.isEnabled } ?: return BandStatus.BluetoothOff
        if (adapter.bondedDevices.any { it.name?.contains("Fitbit Air", ignoreCase = true) == true }) {
            BandStatus.Paired
        } else {
            BandStatus.NotPaired
        }
    }.getOrDefault(BandStatus.Unknown)

    fun keepTestConnectionWarm(enabled: Boolean) {
        warmingForTests = enabled
        if (!warmingForCall) client.keepLinkWarm(enabled)
    }

    private fun keepCallConnectionWarm(enabled: Boolean) {
        warmingForCall = enabled
        if (!warmingForTests) client.keepLinkWarm(enabled)
    }

    @SuppressLint("WakelockTimeout")
    suspend fun buzz(
        pattern: BuzzPattern,
        expiresAt: Long = Long.MAX_VALUE,
        mayPulse: () -> Boolean = { true },
        onDelivered: (Long) -> Unit = {},
    ) = withContext(Dispatchers.Main.immediate) {
        session.withLock {
            if (!mayPulse()) return@withLock
            val now = SystemClock.elapsedRealtime()
            val deadline = minOf(now + pattern.deliveryMillis, expiresAt)
            if (deadline <= now) return@withLock
            val wakeLock = power?.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "air:alert")
            wakeLock?.acquire(deadline - now + HANDOFF_MILLIS)
            try {
                if (pattern == BuzzPattern.Call) keepCallConnectionWarm(true)
                for ((index, burst) in pattern.bursts.withIndex()) {
                    val remaining = deadline - SystemClock.elapsedRealtime()
                    if (remaining <= 0 || !ring(burst.pulses, remaining)) break
                    val handoff = client.commandMetrics().lastOrNull()?.handoffMs ?: 0L
                    val acknowledgedAt = SystemClock.elapsedRealtime() - handoff
                    if (index == 0) onDelivered(acknowledgedAt)
                    if (index == pattern.bursts.lastIndex) break
                    val next = acknowledgedAt + burst.pauseAfterMillis
                    if (next >= deadline) break
                    delay(next - SystemClock.elapsedRealtime())
                    if (!mayPulse()) break
                }
            } finally {
                if (pattern == BuzzPattern.Call) keepCallConnectionWarm(false)
                if (wakeLock?.isHeld == true) wakeLock.release()
            }
        }
    }

    private suspend fun ring(pulses: Int, remaining: Long): Boolean {
        val result = CompletableDeferred<Boolean>()
        client.ring(pulses = pulses) { response ->
            result.complete(response.getOrNull()?.pulses == pulses)
        }
        try {
            return withTimeoutOrNull(remaining) { result.await() } ?: false
        } finally {
            if (!result.isCompleted) {
                client.stopRing()
                withContext(NonCancellable) {
                    withTimeoutOrNull(HANDOFF_MILLIS) { result.join() }
                }
            }
        }
    }

    private companion object {
        const val HANDOFF_MILLIS = 12_000L
    }
}
