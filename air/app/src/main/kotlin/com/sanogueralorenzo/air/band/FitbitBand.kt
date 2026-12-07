package com.sanogueralorenzo.air.band

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.content.Context
import android.os.PowerManager
import dev.airpulse.fitbit_air.AirLink
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import kotlin.coroutines.resume

internal enum class BandStatus { Unknown, Paired, NotPaired, BluetoothOff }

internal class FitbitBand(private val context: Context) {
    private val bluetooth = context.getSystemService(BluetoothManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    private val delivery = Mutex()
    private var testConnection: Pair<BluetoothDevice, AirLink>? = null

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

    fun prepareTestConnection(): AutoCloseable? {
        val device = runCatching { enabledAdapter()?.let(::bondedAir) }.getOrNull() ?: return null
        testConnection?.second?.stopWarming()
        val link = AirLink(context, device)
        testConnection = device to link
        link.warm()
        return AutoCloseable {
            if (testConnection?.second === link) testConnection = null
            link.stopWarming()
        }
    }

    suspend fun buzz(
        pattern: AirLink.Pattern,
        expiresAt: Long = Long.MAX_VALUE,
        mayPulse: () -> Boolean = { true },
        reuseTestConnection: Boolean = false,
        callEnded: Deferred<Unit>? = null,
        onDelivered: (Long) -> Unit = {},
    ) = withContext(Dispatchers.Main.immediate) {
        if (!delivery.tryLock()) return@withContext
        try {
            val device = runCatching { enabledAdapter()?.let(::bondedAir) }.getOrNull() ?: return@withContext
            val link = testConnection?.takeIf { reuseTestConnection && it.first == device }?.second
            send(
                link ?: AirLink(context, device), pattern, expiresAt, mayPulse, callEnded, onDelivered,
                temporary = link == null,
            )
        } finally {
            delivery.unlock()
        }
    }

    @SuppressLint("WakelockTimeout")
    private suspend fun send(
        link: AirLink,
        pattern: AirLink.Pattern,
        expiresAt: Long,
        mayPulse: () -> Boolean,
        callEnded: Deferred<Unit>?,
        onDelivered: (Long) -> Unit,
        temporary: Boolean,
    ) {
        val wakeLock = power?.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "air:alert")
        wakeLock?.acquire(pattern.maxWakeMillis)
        var completed = false
        try {
            completed = withTimeoutOrNull(pattern.maxWakeMillis) {
                val stopOnCallEnd = callEnded?.let { ended ->
                    if (ended.isCompleted) return@withTimeoutOrNull Unit
                    launch {
                        ended.await()
                        link.cancelRing()
                    }
                }
                try {
                    suspendCancellableCoroutine<Unit> { response ->
                        link.ring(pattern, expiresAt, mayPulse, onDelivered) {
                            response.resume(Unit)
                        }
                    }
                } finally {
                    stopOnCallEnd?.cancel()
                }
            } != null
        } finally {
            try {
                if (temporary) link.close() else if (!completed) link.cancelRing()
            } finally {
                if (wakeLock?.isHeld == true) wakeLock.release()
            }
        }
    }
}
