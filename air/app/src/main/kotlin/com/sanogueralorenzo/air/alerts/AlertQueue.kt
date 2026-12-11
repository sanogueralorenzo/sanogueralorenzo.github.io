package com.sanogueralorenzo.air.alerts

import android.os.SystemClock
import kotlinx.coroutines.channels.Channel

internal class AlertQueue {
    private val changes = Channel<Unit>(Channel.CONFLATED)
    private val ringingUntil = linkedMapOf<String, Long>()
    private val calls = linkedMapOf<String, WristAlert>()
    private val seen = linkedMapOf<Pair<String, Boolean>, Long>()
    private var pending: WristAlert? = null

    fun post(alert: WristAlert, eligible: Boolean) {
        val now = SystemClock.elapsedRealtime()
        ringingUntil.values.removeAll { it <= now }
        val call = alert.kind == AlertKind.Call
        val id = alert.key to call
        if ((seen[id] ?: Long.MIN_VALUE) >= alert.postedAt) return
        seen.remove(id)
        seen[id] = alert.postedAt
        if (seen.size > MAX_KEYS) seen.remove(seen.keys.first())

        if (call) {
            if (ringingUntil.put(alert.key, now + RINGING_TIMEOUT_MILLIS) != null) return
            if (ringingUntil.size > MAX_KEYS) ringingUntil.remove(ringingUntil.keys.first())
            pending = null
            if (!eligible) return
            calls[alert.key] = alert
            if (calls.size > MAX_CALLS) calls.remove(calls.keys.first())
        } else {
            if (!eligible || ringingUntil.isNotEmpty()) return
            val current = pending
            if (current?.kind != AlertKind.Calendar || alert.kind == AlertKind.Calendar ||
                current.expiresAt <= now
            ) {
                pending = alert
            }
        }
        changes.trySend(Unit)
    }

    fun remove(key: String) {
        stopCall(key)
        seen.remove(key to false)
        if (pending?.key == key) pending = null
    }

    fun stopCall(key: String) {
        seen.remove(key to true)
        ringingUntil.remove(key)
        calls.remove(key)
    }

    fun clear() {
        ringingUntil.clear()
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
        const val RINGING_TIMEOUT_MILLIS = 60_000L
    }
}
