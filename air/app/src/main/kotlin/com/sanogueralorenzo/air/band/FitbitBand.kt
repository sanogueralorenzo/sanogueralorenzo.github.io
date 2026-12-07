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
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import kotlin.coroutines.resume

internal enum class BandStatus { Unknown, Paired, NotPaired, BluetoothOff }

internal class FitbitBand(private val context: Context) {
    private val bluetooth = context.getSystemService(BluetoothManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    private val session = Mutex()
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

    suspend fun keepTestConnectionWarm(): Unit = withContext(Dispatchers.Main.immediate) {
        val device = pairedDevice() ?: return@withContext
        val connection = device to AirLink(context, device)
        try {
            session.withLock {
                releaseTestConnection()
                ensureActive()
                testConnection = connection
                connection.second.warm()
            }
            awaitCancellation()
        } finally {
            withContext(NonCancellable) {
                session.withLock {
                    if (testConnection === connection) releaseTestConnection()
                }
            }
        }
    }

    private suspend fun releaseTestConnection() {
        val link = testConnection?.second ?: return
        testConnection = null
        withContext(NonCancellable) {
            suspendCancellableCoroutine<Unit> { response ->
                link.stopWarming { response.resume(Unit) }
            }
        }
    }

    private fun pairedDevice(): BluetoothDevice? =
        runCatching { enabledAdapter()?.let(::bondedAir) }.getOrNull()

    suspend fun buzz(
        pattern: AirLink.Pattern,
        expiresAt: Long = Long.MAX_VALUE,
        mayPulse: () -> Boolean = { true },
        callEnded: Deferred<Unit>? = null,
        onDelivered: (Long) -> Unit = {},
    ) = withContext(Dispatchers.Main.immediate) {
        session.withLock {
            val device = pairedDevice() ?: return@withLock
            if (testConnection?.first != device) releaseTestConnection()
            val link = testConnection?.second
            if (link != null) awaitHandoff(link)
            if (!mayPulse()) return@withLock
            send(
                link ?: AirLink(context, device), pattern, expiresAt, mayPulse, callEnded, onDelivered,
                temporary = link == null,
            )
        }
    }

    private suspend fun awaitHandoff(link: AirLink) {
        suspendCancellableCoroutine<Unit> { response ->
            link.afterHandoff { response.resume(Unit) }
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
                if (temporary) {
                    link.close()
                } else if (!completed) {
                    link.cancelRing()
                    withContext(NonCancellable) { awaitHandoff(link) }
                }
            } finally {
                if (wakeLock?.isHeld == true) wakeLock.release()
            }
        }
    }
}
