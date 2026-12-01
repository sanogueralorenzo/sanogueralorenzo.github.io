package com.sanogueralorenzo.air.relay

import android.os.SystemClock
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.withTimeoutOrNull

internal class AlertQueue {
    private val changes = Channel<Unit>(Channel.CONFLATED)
    private val ringing = linkedSetOf<String>()
    private val calls = linkedMapOf<String, WristAlert>()
    private val seen = linkedMapOf<String, Long>()
    private var pending: WristAlert? = null
    private var ordinaryAfter = 0L

    fun post(alert: WristAlert) {
        if (alert.kind == AlertKind.Call) {
            if (!ringing.add(alert.key)) return
            if (ringing.size > MAX_KEYS) ringing.remove(ringing.first())
            calls[alert.key] = alert
            if (calls.size > MAX_CALLS) calls.remove(calls.keys.first())
        } else {
            if ((seen[alert.key] ?: Long.MIN_VALUE) >= alert.postedAt) return
            seen.remove(alert.key)
            seen[alert.key] = alert.postedAt
            if (seen.size > MAX_KEYS) seen.remove(seen.keys.first())
            val current = pending
            if (current?.kind != AlertKind.Calendar || alert.kind == AlertKind.Calendar ||
                current.expiresAt <= SystemClock.elapsedRealtime()
            ) {
                pending = alert
            }
        }
        changes.trySend(Unit)
    }

    fun remove(key: String) {
        stopCall(key)
        seen.remove(key)
        if (pending?.key == key) pending = null
    }

    fun stopCall(key: String) {
        ringing.remove(key)
        calls.remove(key)
    }

    fun clear() {
        ringing.clear()
        calls.clear()
        seen.clear()
        pending = null
    }

    fun finished() {
        ordinaryAfter = SystemClock.elapsedRealtime() + COOLDOWN_MILLIS
    }

    suspend fun next(): WristAlert {
        while (true) {
            val now = SystemClock.elapsedRealtime()
            calls.values.removeAll { it.expiresAt <= now }
            calls.values.firstOrNull()?.let {
                calls.remove(it.key)
                return it
            }

            val alert = pending
            if (alert == null || alert.expiresAt <= now) {
                pending = null
                changes.receive()
            } else if (now >= ordinaryAfter) {
                pending = null
                return alert
            } else {
                val delay = minOf(ordinaryAfter, alert.expiresAt) - now
                withTimeoutOrNull(delay) { changes.receive() }
            }
        }
    }

    private companion object {
        const val COOLDOWN_MILLIS = 15_000L
        const val MAX_KEYS = 128
        const val MAX_CALLS = 4
    }
}
