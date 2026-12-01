package dev.airpulse.fitbit_air

/**
 * Passive view of the shared tracker channel before our session starts.
 *
 * Every GATT client on the link receives the Air's tracker notifications.
 * Google Health's foreground polling is about 107 bytes per second; a sync is
 * a burst of large packets (thousands of bytes per second). Starting our
 * session during a sync makes that sync fail, so commands wait until the
 * channel is quiet. Only timing and sizes are recorded; payloads are encrypted.
 */
internal class AirChannelActivity(private val startedAt: Long) {
    private val packets = ArrayDeque<Pair<Long, Int>>()
    private var observedTraffic = false

    fun record(nowMillis: Long, size: Int) {
        observedTraffic = true
        packets.addLast(nowMillis to size)
        trim(nowMillis)
    }

    fun isWaiting(nowMillis: Long): Boolean {
        val elapsed = nowMillis - startedAt
        if (!observedTraffic && elapsed >= QUIET_START_MILLIS) return false
        trim(nowMillis)
        return elapsed < OBSERVE_MILLIS || packets.sumOf { it.second } >= BUSY_BYTES
    }

    private fun trim(nowMillis: Long) {
        while (packets.isNotEmpty() && nowMillis - packets.first().first > QUIET_WINDOW_MILLIS) {
            packets.removeFirst()
        }
    }

    private companion object {
        const val OBSERVE_MILLIS = 700L
        const val QUIET_WINDOW_MILLIS = 1_200L
        const val BUSY_BYTES = 400
        const val QUIET_START_MILLIS = 300L
    }
}
