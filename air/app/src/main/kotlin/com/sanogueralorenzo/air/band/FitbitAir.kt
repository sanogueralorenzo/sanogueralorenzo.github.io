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
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull

internal enum class BandStatus { Unknown, Paired, NotPaired, BluetoothOff }

internal enum class BuzzPattern(val pulses: Int, val deliveryMillis: Long = 10_000L) {
    Alert(1),
    Calendar(2),
    Call(3, deliveryMillis = 30_000L),
}

internal class FitbitAir(context: Context) {
    private val bluetooth = context.getSystemService(BluetoothManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    private val client = AirClient(context)
    private val session = Mutex()

    @SuppressLint("MissingPermission")
    fun status(): BandStatus = runCatching {
        val adapter = bluetooth?.adapter?.takeIf { it.isEnabled } ?: return BandStatus.BluetoothOff
        if (adapter.bondedDevices.any { it.name?.contains("Fitbit Air", ignoreCase = true) == true }) {
            BandStatus.Paired
        } else {
            BandStatus.NotPaired
        }
    }.getOrDefault(BandStatus.Unknown)

    fun keepTestConnectionWarm(enabled: Boolean) = client.keepLinkWarm(enabled)

    @SuppressLint("WakelockTimeout")
    suspend fun buzz(
        pattern: BuzzPattern,
        expiresAt: Long = Long.MAX_VALUE,
        mayPulse: () -> Boolean = { true },
        onDelivered: (Long) -> Unit = {},
    ) = withContext(Dispatchers.Main.immediate) {
        session.withLock {
            if (!mayPulse()) return@withLock
            val remaining = minOf(pattern.deliveryMillis, expiresAt - SystemClock.elapsedRealtime())
            if (remaining <= 0) return@withLock
            val wakeLock = power?.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "air:alert")
            wakeLock?.acquire(remaining + HANDOFF_MILLIS)
            try {
                if (!ring(pattern.pulses, remaining)) return@withLock
                val handoff = client.commandMetrics().lastOrNull()?.handoffMs ?: 0L
                onDelivered(SystemClock.elapsedRealtime() - handoff)
            } finally {
                if (wakeLock?.isHeld == true) wakeLock.release()
            }
        }
    }

    private suspend fun ring(pulses: Int, remaining: Long): Boolean {
        val result = CompletableDeferred<Boolean>()
        client.ring(gapMillis = 300L, maxMillis = 5_000L, pulses = pulses) { response ->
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
