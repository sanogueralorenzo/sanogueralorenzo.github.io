package com.sanogueralorenzo.air.relay

import android.os.SystemClock
import kotlinx.coroutines.channels.Channel

internal class AlertQueue {
    private val changes = Channel<Unit>(Channel.CONFLATED)
    private val ringing = linkedSetOf<String>()
    private val calls = linkedMapOf<String, WristAlert>()
    private val seen = linkedMapOf<String, Long>()
    private var pending: WristAlert? = null

    fun post(alert: WristAlert, eligible: Boolean) {
        if (alert.kind == AlertKind.Call) {
            if (!ringing.add(alert.key)) return
            if (ringing.size > MAX_KEYS) ringing.remove(ringing.first())
            pending = null
            if (!eligible) return
            calls[alert.key] = alert
            if (calls.size > MAX_CALLS) calls.remove(calls.keys.first())
        } else {
            if ((seen[alert.key] ?: Long.MIN_VALUE) >= alert.postedAt) return
            seen.remove(alert.key)
            seen[alert.key] = alert.postedAt
            if (seen.size > MAX_KEYS) seen.remove(seen.keys.first())
            if (!eligible || ringing.isNotEmpty()) return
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

    suspend fun next(): WristAlert {
        while (true) {
            val now = SystemClock.elapsedRealtime()
            calls.values.removeAll { it.expiresAt <= now }
            calls.values.firstOrNull()?.let {
                calls.remove(it.key)
                return it
            }

            val alert = pending
            pending = null
            if (alert != null && alert.expiresAt > now) return alert
            changes.receive()
        }
    }

    private companion object {
        const val MAX_KEYS = 128
        const val MAX_CALLS = 4
    }
}
