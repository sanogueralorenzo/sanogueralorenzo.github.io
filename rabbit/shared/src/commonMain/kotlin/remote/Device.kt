package remote

import io.ktor.client.engine.HttpClientEngine

data class Recording(val type: String, val bytes: ByteArray)

interface Device {
    val cameraAvailable: Boolean
    suspend fun pick(source: Attachment): SharedContent?
    var recentHours: Int
    var openThread: String
    fun load(): String
    fun save(value: String)
    fun engine(certificate: String): HttpClientEngine
    suspend fun start()
    fun level(): Float
    suspend fun finish(): Recording
    fun cancel()
}
