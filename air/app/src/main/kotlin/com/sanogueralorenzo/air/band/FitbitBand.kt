package com.sanogueralorenzo.air.band

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.content.Context
import android.os.PowerManager
import dev.airpulse.fitbit_air.AirLink
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import kotlin.coroutines.resume

internal enum class BandStatus { Unknown, Paired, NotPaired, BluetoothOff }
internal enum class BuzzResult { Sent, Busy, BluetoothOff, NotPaired, Unavailable }

internal class FitbitBand(private val context: Context) {
    private val bluetooth = context.getSystemService(BluetoothManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    private val delivery = Mutex()

    fun status(): BandStatus = runCatching {
        val adapter = enabledAdapter() ?: return BandStatus.BluetoothOff
        if (bondedAir(adapter) == null) BandStatus.NotPaired else BandStatus.Paired
    }.getOrDefault(BandStatus.Unknown)

    @SuppressLint("MissingPermission")
    private fun enabledAdapter(): BluetoothAdapter? = bluetooth?.adapter?.takeIf { it.isEnabled }

    @SuppressLint("MissingPermission")
    private fun bondedAir(adapter: BluetoothAdapter): BluetoothDevice? = adapter.bondedDevices.firstOrNull {
        it.name?.contains("Fitbit Air", ignoreCase = true) == true
    }

    suspend fun buzz(
        pattern: AirLink.Pattern,
        expiresAt: Long = Long.MAX_VALUE,
        mayPulse: () -> Boolean = { true },
        onDelivered: (Long) -> Unit = {},
    ): BuzzResult = withContext(Dispatchers.Main.immediate) {
        if (!delivery.tryLock()) return@withContext BuzzResult.Busy
        try {
            val device = runCatching {
                val adapter = enabledAdapter() ?: return@withContext BuzzResult.BluetoothOff
                bondedAir(adapter)
            }.getOrElse { return@withContext BuzzResult.Unavailable }
                ?: return@withContext BuzzResult.NotPaired
            send(device, pattern, expiresAt, mayPulse, onDelivered)
        } finally {
            delivery.unlock()
        }
    }

    @SuppressLint("WakelockTimeout")
    private suspend fun send(
        device: BluetoothDevice,
        pattern: AirLink.Pattern,
        expiresAt: Long,
        mayPulse: () -> Boolean,
        onDelivered: (Long) -> Unit,
    ): BuzzResult {
        val link = AirLink(context, device)
        val wakeLock = power?.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "air:alert")
        wakeLock?.acquire(pattern.maxWakeMillis)
        return try {
            withTimeoutOrNull(pattern.maxWakeMillis) {
                suspendCancellableCoroutine { response ->
                    link.ring(pattern, expiresAt, mayPulse, onDelivered) { sent ->
                        response.resume(if (sent) BuzzResult.Sent else BuzzResult.Unavailable)
                    }
                }
            } ?: BuzzResult.Unavailable
        } finally {
            try {
                link.close()
            } finally {
                if (wakeLock?.isHeld == true) wakeLock.release()
            }
        }
    }
}
