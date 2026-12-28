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

internal enum class BuzzPattern(val pulses: Int, val bursts: Int = 1, val deliveryMillis: Long = 10_000L) {
    Alert(1),
    Calendar(2),
    Call(3, bursts = 3, deliveryMillis = 30_000L),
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
                for (burst in 1..pattern.bursts) {
                    val remaining = deadline - SystemClock.elapsedRealtime()
                    if (remaining <= 0 || !ring(pattern.pulses, remaining)) break
                    val handoff = client.commandMetrics().lastOrNull()?.handoffMs ?: 0L
                    val acknowledgedAt = SystemClock.elapsedRealtime() - handoff
                    if (burst == 1) onDelivered(acknowledgedAt)
                    if (burst == pattern.bursts) break
                    val next = acknowledgedAt + BURST_PAUSE_MILLIS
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
        const val BURST_PAUSE_MILLIS = 3_000L
        const val HANDOFF_MILLIS = 12_000L
    }
}
