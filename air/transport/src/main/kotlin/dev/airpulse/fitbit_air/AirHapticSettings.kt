package dev.airpulse.fitbit_air

internal object AirHapticSettings {
    private val low = byteArrayOf(10, 4, 10, 2, 8, 2)
    private val high = byteArrayOf(10, 4, 10, 2, 8, 3)

    fun alternate(current: ByteArray): ByteArray = when {
        current.contentEquals(low) -> high
        current.contentEquals(high) -> low
        else -> error("Air returned an unsupported haptic setting.")
    }
}
