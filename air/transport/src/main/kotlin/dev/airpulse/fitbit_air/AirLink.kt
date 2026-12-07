package dev.airpulse.fitbit_air

import android.annotation.SuppressLint
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothGatt
import android.bluetooth.BluetoothGattCallback
import android.bluetooth.BluetoothGattCharacteristic
import android.bluetooth.BluetoothGattDescriptor
import android.bluetooth.BluetoothProfile
import android.content.Context
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import com.fitbit.goldengate.bindings.coap.CoapEndpoint
import com.fitbit.goldengate.bindings.coap.data.Method
import com.fitbit.goldengate.bindings.coap.data.OutgoingRequestBuilder
import com.fitbit.goldengate.bindings.dtls.DtlsProtocolStatus.TlsProtocolState.TLS_STATE_ERROR
import com.fitbit.goldengate.bindings.dtls.DtlsProtocolStatus.TlsProtocolState.TLS_STATE_SESSION
import com.fitbit.goldengate.bindings.dtls.TlsKeyResolver
import com.fitbit.goldengate.bindings.io.RxSource
import com.fitbit.goldengate.bindings.io.TxSink
import com.fitbit.goldengate.bindings.node.BluetoothAddressNodeKey
import com.fitbit.goldengate.bindings.node.NodeKey
import com.fitbit.goldengate.bindings.stack.DtlsSocketNetifGattlink
import com.fitbit.goldengate.bindings.stack.Stack
import com.fitbit.goldengate.bindings.stack.StackEvent
import io.reactivex.Single
import io.reactivex.disposables.CompositeDisposable
import java.util.UUID
import java.util.concurrent.TimeUnit

@SuppressLint("MissingPermission")
class AirLink(private val context: Context, private val device: BluetoothDevice) {
    enum class Pattern(
        internal val pulses: Int,
        internal val deliveryMillis: Long = 10_000L,
        internal val syncWaitMillis: Long = 2_000L,
        internal val handshakeAttempts: Int = 1,
    ) {
        Alert(1),
        CurrentStrengthTest(1),
        Calendar(2),
        Call(3, 30_000L, 10_000L, 2);

        val maxWakeMillis: Long get() = deliveryMillis + HANDOFF_TIMEOUT_MS + 2_000L
    }

    private val handler = Handler(Looper.getMainLooper())
    private val gattCallbacks = AirSessionCallbacks({ gatt }) { action -> handler.post { action() } }
    private val sessionCallbacks = AirSessionCallbacks({ endpoint }) { action -> handler.post { action() } }
    private val disposables = CompositeDisposable()
    private val txQueue = ArrayDeque<ByteArray>()
    private var ring: Ring? = null
    private var gatt: BluetoothGatt? = null
    private var keepConnected = false
    private var txCharacteristic: BluetoothGattCharacteristic? = null
    private var txSink: TxSink? = null
    private var rxSource: RxSource? = null
    private var stack: Stack? = null
    private var endpoint: CoapEndpoint? = null
    private var writeInFlight = false
    private var sessionStarted = false
    private var timeout: Runnable? = null
    private var handoff: Handoff? = null
    private var linkBoosted = false
    private var handshakeAttempts = 0
    private var handshakeDeadline: Runnable? = null
    private var channelActivity: AirChannelActivity? = null
    private var holdTick: Runnable? = null

    fun warm() {
        keepConnected = true
        if (gatt != null) return
        setTimeout(WARM_CONNECT_TIMEOUT_MS) { finish(0) }
        connect()
    }

    fun stopWarming(onComplete: () -> Unit) {
        keepConnected = false
        if (handoff == null) finish(0)
        afterHandoff(onComplete)
    }

    fun afterHandoff(onComplete: () -> Unit) {
        val pending = handoff
        if (pending == null) {
            onComplete()
        } else {
            val done = pending.done
            pending.done = {
                done()
                onComplete()
            }
        }
    }

    fun cancelRing() {
        if (ring != null && handoff == null) finish(0)
    }

    fun ring(
        pattern: Pattern,
        expiresAt: Long,
        mayPulse: () -> Boolean,
        onDelivered: (Long) -> Unit,
        onComplete: () -> Unit,
    ) {
        val now = SystemClock.elapsedRealtime()
        val deadline = minOf(now + pattern.deliveryMillis, expiresAt)
        if (deadline <= now || ring != null || handoff != null || !mayPulse()) {
            onComplete()
            return
        }
        ring = Ring(pattern, deadline, mayPulse, onDelivered, onComplete)
        setTimeout(deadline - now) { finish(0) }
        val coap = endpoint
        if (sessionStarted && coap != null) runRing(coap) else if (gatt == null) connect()
    }

    private fun connect() {
        val callback = object : BluetoothGattCallback() {
            override fun onConnectionStateChange(
                g: BluetoothGatt,
                status: Int,
                newState: Int,
            ) = gattCallbacks.dispatch(g) {
                when {
                    status != BluetoothGatt.GATT_SUCCESS || newState == BluetoothProfile.STATE_DISCONNECTED ->
                        finish(0, handOff = false)
                    newState == BluetoothProfile.STATE_CONNECTED -> if (!g.discoverServices()) {
                        finish(0, handOff = false)
                    }
                }
            }

            override fun onServicesDiscovered(g: BluetoothGatt, status: Int) = gattCallbacks.dispatch(g) {
                if (status != BluetoothGatt.GATT_SUCCESS) {
                    finish(0, handOff = false)
                    return@dispatch
                }
                val rx = g.getService(TRACKER_SERVICE)?.getCharacteristic(TRACKER_RX)
                val cccd = rx?.getDescriptor(CCCD)
                if (rx == null || cccd == null || !g.setCharacteristicNotification(rx, true)) {
                    finish(0)
                    return@dispatch
                }
                if (g.writeDescriptor(cccd, BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE) != BluetoothGatt.GATT_SUCCESS) {
                    finish(0)
                }
            }

            override fun onDescriptorWrite(
                g: BluetoothGatt,
                descriptor: BluetoothGattDescriptor,
                status: Int,
            ) = gattCallbacks.dispatch(g) {
                if (descriptor.uuid != CCCD) return@dispatch
                if (status != BluetoothGatt.GATT_SUCCESS) {
                    finish(0)
                    return@dispatch
                }
                channelActivity = AirChannelActivity(SystemClock.elapsedRealtime())
                holdWhileChannelBusy(g)
            }

            override fun onCharacteristicChanged(
                g: BluetoothGatt,
                characteristic: BluetoothGattCharacteristic,
                value: ByteArray,
            ) = gattCallbacks.dispatch(g) {
                if (characteristic.uuid != TRACKER_RX) return@dispatch
                channelActivity?.record(SystemClock.elapsedRealtime(), value.size)
                val source = rxSource ?: return@dispatch
                source.receiveData(value).subscribe({}, {
                    gattCallbacks.dispatch(g) { if (rxSource === source) finish(0) }
                })
            }

            override fun onCharacteristicWrite(
                g: BluetoothGatt,
                characteristic: BluetoothGattCharacteristic,
                status: Int,
            ) = gattCallbacks.dispatch(g) {
                writeInFlight = false
                if (status == BluetoothGatt.GATT_SUCCESS) writeNextPacket(g) else finish(0)
            }
        }
        gatt = runCatching { device.connectGatt(context, false, callback, BluetoothDevice.TRANSPORT_LE) }.getOrNull()
        if (gatt == null) finish(0, handOff = false)
    }

    private fun holdWhileChannelBusy(activeGatt: BluetoothGatt) {
        val startedAt = SystemClock.elapsedRealtime()
        val waitUntil = startedAt + (ring?.pattern ?: Pattern.Alert).syncWaitMillis
        val activity = channelActivity ?: return
        val tick = object : Runnable {
            override fun run() {
                if (channelActivity !== activity || activeGatt !== gatt) return
                val now = SystemClock.elapsedRealtime()
                if (activity.isWaiting(now)) {
                    if (now >= waitUntil) finish(0) else handler.postDelayed(this, HOLD_TICK_MS)
                    return
                }
                channelActivity = null
                holdTick = null
                if (mayStartSession()) startGoldenGate(activeGatt) else finish(0)
            }
        }
        holdTick = tick
        tick.run()
    }

    private fun startGoldenGate(activeGatt: BluetoothGatt) {
        if (activeGatt !== gatt || txSink != null) return
        try {
            val service = activeGatt.getService(TRACKER_SERVICE)
            val tx = service?.getCharacteristic(TRACKER_TX)
            if (tx == null || service.getCharacteristic(TRACKER_RX) == null) {
                finish(0)
                return
            }
            txCharacteristic = tx
            BundledNativeLoader.initialize()
            val sink = TxSink()
            txSink = sink
            val source = RxSource()
            rxSource = source
            disposables.add(sink.dataObservable.subscribe({ data ->
                gattCallbacks.dispatch(activeGatt) {
                    if (txSink !== sink) return@dispatch
                    synchronized(txQueue) { txQueue.addLast(data) }
                    writeNextPacket(activeGatt)
                }
            }, { gattCallbacks.dispatch(activeGatt) { if (txSink === sink) finish(0) } }))
            val newStack = Stack(
                BluetoothAddressNodeKey(device.address),
                sink.thisPointer,
                source.thisPointer,
                DtlsSocketNetifGattlink(),
                false,
            )
            stack = newStack
            val coap = CoapEndpoint()
            endpoint = coap
            coap.attach(newStack)
            disposables.add(newStack.dtlsEventObservable.subscribe({ state ->
                sessionCallbacks.dispatch(coap) {
                    when {
                        state.state == TLS_STATE_ERROR && sessionStarted -> finish(0)
                        state.state == TLS_STATE_ERROR && state.lastError == LOST_HANDSHAKE_RACE ->
                            expediteHandshakeRetry(activeGatt, coap)
                        state.state == TLS_STATE_SESSION && !sessionStarted -> {
                            sessionStarted = true
                            handshakeDeadline?.let(handler::removeCallbacks)
                            handshakeDeadline = null
                            if (!linkBoosted) {
                                linkBoosted = activeGatt.requestConnectionPriority(BluetoothGatt.CONNECTION_PRIORITY_HIGH)
                            }
                            if (ring == null) clearTimeout() else runRing(coap)
                        }
                    }
                }
            }, { sessionCallbacks.dispatch(coap) { finish(0) } }))
            handshakeAttempts++
            scheduleHandshakeRetry(activeGatt, coap, HANDSHAKE_RETRY_MS)
            newStack.start()
        } catch (_: Throwable) {
            finish(0)
        }
    }

    private fun expediteHandshakeRetry(activeGatt: BluetoothGatt, coap: CoapEndpoint) {
        if (sessionStarted || endpoint !== coap) return
        if (handshakeAttempts >= handshakeLimit()) {
            finish(0)
            return
        }
        handshakeDeadline?.let(handler::removeCallbacks)
        scheduleHandshakeRetry(activeGatt, coap, LOST_RACE_RETRY_MS)
    }

    private fun scheduleHandshakeRetry(activeGatt: BluetoothGatt, coap: CoapEndpoint, delay: Long) {
        val deadline = Runnable {
            if (endpoint === coap && !sessionStarted) retryHandshake(activeGatt)
        }
        handshakeDeadline = deadline
        handler.postDelayed(deadline, delay)
    }

    /**
     * A handshake normally completes within ~2 s. When Google Health answers the
     * Air's handshake at the same time, neither may win and ours stalls. No
     * device command has been sent yet, so one fresh attempt is safe.
     */
    private fun retryHandshake(activeGatt: BluetoothGatt) {
        handshakeDeadline = null
        if (handshakeAttempts >= handshakeLimit() || !mayStartSession() || !disposeSession()) {
            finish(0)
            return
        }
        startGoldenGate(activeGatt)
    }

    private fun handshakeLimit(): Int = ring?.pattern?.handshakeAttempts ?: WARM_HANDSHAKE_ATTEMPTS

    private fun mayStartSession(): Boolean = ring?.isAllowed() ?: keepConnected

    private fun readIntensity(coap: CoapEndpoint): Single<Int> {
        val request = OutgoingRequestBuilder("/settings", Method.PUT)
            .expectSuccess(false).forceNonBlockwise(true)
            .body(byteArrayOf(0x0a, 0x01, 0x01)).build()
        return coap.responseFor(request).timeout(3, TimeUnit.SECONDS).flatMap { response ->
            response.body.asData().map { body ->
                if (response.responseCode.responseClass.toInt() != 2 ||
                    !(body.contentEquals(byteArrayOf(10, 4, 10, 2, 8, 2)) ||
                        body.contentEquals(byteArrayOf(10, 4, 10, 2, 8, 3)))
                ) throw IllegalStateException("Air returned an unsupported haptic setting.")
                body.last().toInt()
            }
        }
    }

    private fun runRing(coap: CoapEndpoint) {
        val operation = ring ?: return
        if (!operation.isAllowed()) {
            finish(0)
            return
        }
        val until = SystemClock.elapsedRealtime() + RING_MILLIS
        disposables.add(readIntensity(coap).flatMap { original ->
            val body = if (operation.pattern == Pattern.CurrentStrengthTest) {
                AirHapticSettings.strength(original)
            } else {
                AirHapticSettings.tap(original)
            }
            sendBurst(coap, operation, body, until).flatMap firstBurst@{ count ->
                if (count != operation.pattern.pulses) return@firstBurst Single.just(count)
                val acknowledgedAt = SystemClock.elapsedRealtime()
                sessionCallbacks.dispatch(coap) { operation.onDelivered(acknowledgedAt) }
                if (operation.pattern == Pattern.Call) {
                    repeatCallBursts(coap, operation, body, acknowledgedAt).map { count }
                } else {
                    Single.just(count)
                }
            }
        }.subscribe(
            { count -> sessionCallbacks.dispatch(coap) { finish(count) } },
            { sessionCallbacks.dispatch(coap) { finish(0) } },
        ))
    }

    private fun repeatCallBursts(
        coap: CoapEndpoint,
        operation: Ring,
        body: ByteArray,
        firstBurstAt: Long,
    ): Single<Int> {
        fun repeatAt(offsetMillis: Long): Single<Int> = Single.defer {
            val delay = firstBurstAt + offsetMillis - SystemClock.elapsedRealtime()
            if (delay <= 0 || !operation.isAllowed()) return@defer Single.just(0)
            Single.timer(delay, TimeUnit.MILLISECONDS).flatMap {
                sendBurst(coap, operation, body, SystemClock.elapsedRealtime() + RING_MILLIS)
            }
        }
        return repeatAt(FIRST_CALL_REPEAT_MILLIS).flatMap { sent ->
            if (sent == operation.pattern.pulses) repeatAt(SECOND_CALL_REPEAT_MILLIS) else Single.just(sent)
        }
    }

    private fun sendBurst(coap: CoapEndpoint, operation: Ring, body: ByteArray, until: Long): Single<Int> {
        fun ringing() = SystemClock.elapsedRealtime() < until && operation.isAllowed()
        fun pulse(remaining: Int, sent: Int): Single<Int> = Single.defer {
            if (!ringing()) return@defer Single.just(sent)
            postSettings(coap, body).map { sent + 1 }.onErrorReturnItem(sent)
        }.flatMap { count ->
            if (remaining <= 1 || !ringing()) Single.just(count)
            else Single.timer(PULSE_GAP_MILLIS, TimeUnit.MILLISECONDS).flatMap {
                pulse(remaining - 1, count)
            }
        }
        return pulse(operation.pattern.pulses, 0)
    }

    private fun postSettings(coap: CoapEndpoint, body: ByteArray): Single<Boolean> {
        val request = OutgoingRequestBuilder("/settings", Method.POST)
            .expectSuccess(false).forceNonBlockwise(true).maxResendCount(0)
            .body(body).build()
        return coap.responseFor(request).timeout(3, TimeUnit.SECONDS).map { response ->
            if (response.responseCode.responseClass.toInt() != 2) {
                throw IllegalStateException("Air rejected haptic setting change.")
            }
            true
        }
    }

    private fun writeNextPacket(activeGatt: BluetoothGatt) {
        if (writeInFlight) return
        val characteristic = txCharacteristic ?: return
        val packet = synchronized(txQueue) { txQueue.removeFirstOrNull() } ?: return
        writeInFlight = true
        val accepted = activeGatt.writeCharacteristic(
            characteristic, packet, BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE,
        ) == BluetoothGatt.GATT_SUCCESS
        if (!accepted) {
            writeInFlight = false
            synchronized(txQueue) { txQueue.addFirst(packet) }
        }
    }

    private fun finish(count: Int, handOff: Boolean = true) {
        val operation = ring
        handoff?.let {
            completeHandoff(it)
            return
        }
        val sent = operation != null && count == operation.pattern.pulses
        val report = {
            ring = null
            operation?.onComplete()
            Unit
        }
        when {
            keepConnected && sent -> {
                clearTimeout()
                report()
            }
            handOff -> handOffTrackerChannel(report)
            else -> {
                closeTransport()
                report()
            }
        }
    }

    /**
     * Returns the tracker channel to Google Health before releasing the link.
     *
     * The Air has one Gattlink/DTLS channel, shared by every client on the
     * same BLE link. Our session leaves Google Health's Gattlink out of sync,
     * and it otherwise only recovers through its ~60 s ack-timeout watchdog.
     * A fresh Gattlink reset makes the Air offer its normal identity, which
     * this SDK cannot resolve; the Air then resets the link for every client.
     * Google Health obeys that reset, so we go silent at that point and let it
     * complete the handshake alone.
     */
    private fun handOffTrackerChannel(done: () -> Unit) {
        val activeGatt = gatt
        if (activeGatt == null || handshakeAttempts == 0 || txCharacteristic == null) {
            closeTransport()
            done()
            return
        }
        val deadline = Runnable { handoff?.let(::completeHandoff) }
        val pending = Handoff(done, deadline)
        handoff = pending
        clearTimeout()
        handler.postDelayed(deadline, HANDOFF_TIMEOUT_MS)
        try {
            if (!disposeSession()) {
                completeHandoff(pending)
                return
            }
            val sink = TxSink()
            txSink = sink
            val source = RxSource()
            rxSource = source
            disposables.add(sink.dataObservable.subscribe({ data ->
                if (pending.muted) return@subscribe
                gattCallbacks.dispatch(activeGatt) {
                    if (handoff !== pending || txSink !== sink || pending.muted) return@dispatch
                    synchronized(txQueue) { txQueue.addLast(data) }
                    writeNextPacket(activeGatt)
                }
            }, { handler.post { completeHandoff(pending) } }))
            val kick = Stack(
                BluetoothAddressNodeKey(device.address),
                sink.thisPointer,
                source.thisPointer,
                DtlsSocketNetifGattlink(),
                false,
                RefusingTlsKeyResolver,
            )
            stack = kick
            disposables.add(kick.stackEventObservable.subscribe({ event ->
                if (event is StackEvent.GattlinkSessionResent) {
                    pending.muted = true
                    handler.post { completeHandoff(pending) }
                }
            }, { }))
            kick.start()
        } catch (_: Throwable) {
            completeHandoff(pending)
        }
    }

    private fun completeHandoff(pending: Handoff) {
        if (handoff !== pending) return
        closeTransport()
        pending.done()
    }

    private object RefusingTlsKeyResolver : TlsKeyResolver() {
        override fun resolveKey(nodeKey: NodeKey<*>, keyId: ByteArray): ByteArray? = null
    }

    private class Handoff(var done: () -> Unit, val deadline: Runnable) {
        @Volatile var muted = false
    }

    private fun disposeSession(): Boolean {
        val closingEndpoint = endpoint
        val closingStack = stack
        val closingSource = rxSource
        val closingSink = txSink
        endpoint = null
        stack = null
        rxSource = null
        txSink = null
        val released = listOf(
            runCatching { disposables.clear() },
            runCatching { closingEndpoint?.close() },
            runCatching { closingStack?.close() },
            runCatching { closingSource?.close() },
            runCatching { closingSink?.close() },
        ).all { it.isSuccess }
        synchronized(txQueue) { txQueue.clear() }
        return released
    }

    private fun setTimeout(delayMillis: Long, action: () -> Unit) {
        clearTimeout()
        timeout = Runnable(action).also { handler.postDelayed(it, delayMillis) }
    }

    private fun clearTimeout() {
        timeout?.let(handler::removeCallbacks)
        timeout = null
    }

    private fun closeTransport() {
        handoff?.let { pending ->
            handoff = null
            pending.muted = true
            handler.removeCallbacks(pending.deadline)
        }
        val closingGatt = gatt
        gatt = null
        clearTimeout()
        handshakeDeadline?.let(handler::removeCallbacks)
        handshakeDeadline = null
        holdTick?.let(handler::removeCallbacks)
        holdTick = null
        channelActivity = null
        disposeSession()
        txCharacteristic = null
        writeInFlight = false
        sessionStarted = false
        handshakeAttempts = 0
        if (linkBoosted) runCatching {
            closingGatt?.requestConnectionPriority(BluetoothGatt.CONNECTION_PRIORITY_LOW_POWER)
        }
        linkBoosted = false
        runCatching { closingGatt?.disconnect() }
        runCatching { closingGatt?.close() }
    }

    fun close() {
        ring = null
        closeTransport()
    }

    private class Ring(
        val pattern: Pattern,
        val deadline: Long,
        val mayPulse: () -> Boolean,
        val onDelivered: (Long) -> Unit,
        val onComplete: () -> Unit,
    ) {
        fun isAllowed(): Boolean = SystemClock.elapsedRealtime() < deadline && mayPulse()
    }

    private companion object {
        const val RING_MILLIS = 5_000L
        const val PULSE_GAP_MILLIS = 100L
        const val FIRST_CALL_REPEAT_MILLIS = 4_000L
        const val SECOND_CALL_REPEAT_MILLIS = 8_000L
        const val WARM_CONNECT_TIMEOUT_MS = 10_000L
        const val WARM_HANDSHAKE_ATTEMPTS = 2
        const val HANDOFF_TIMEOUT_MS = 10_000L
        const val HANDSHAKE_RETRY_MS = 6_000L
        const val HOLD_TICK_MS = 100L
        const val LOST_RACE_RETRY_MS = 1_500L
        const val LOST_HANDSHAKE_RACE = -1
        val TRACKER_SERVICE = UUID.fromString("abbaff00-e56a-484c-b832-8b17cf6cbfe8")
        val TRACKER_TX = UUID.fromString("abbaff01-e56a-484c-b832-8b17cf6cbfe8")
        val TRACKER_RX = UUID.fromString("abbaff02-e56a-484c-b832-8b17cf6cbfe8")
        val CCCD = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb")
    }
}
