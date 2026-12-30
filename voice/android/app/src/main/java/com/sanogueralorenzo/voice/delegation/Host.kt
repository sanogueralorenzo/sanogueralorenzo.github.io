package com.sanogueralorenzo.voice.delegation

import android.util.Base64
import java.io.IOException
import java.security.KeyStore
import java.security.cert.CertificateFactory
import java.security.cert.X509Certificate
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManagerFactory
import javax.net.ssl.X509TrustManager
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.withTimeout
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener

internal class Host(pairing: String) {
    private val fields = pairing.trim().split(Regex("\\s+"))
    val address = fields[0]
    private val token = fields[2]
    private val client: OkHttpClient

    init {
        require(fields.size == 3 && address.matches(Regex("""(?:[0-9.]+|\[[a-fA-F0-9:]+]):[0-9]{1,5}""")))
        require(Base64.decode(token, Base64.DEFAULT).size == 32)
        val bytes = Base64.decode(fields[1], Base64.DEFAULT)
        val cert = CertificateFactory.getInstance("X.509")
            .generateCertificate(bytes.inputStream()) as X509Certificate
        cert.checkValidity()
        val store = KeyStore.getInstance(KeyStore.getDefaultType()).apply {
            load(null, null)
            setCertificateEntry("agent", cert)
        }
        val trust = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm()).apply {
            init(store)
        }.trustManagers.filterIsInstance<X509TrustManager>().single()
        val tls = SSLContext.getInstance("TLS").apply { init(null, arrayOf(trust), null) }
        client = OkHttpClient.Builder()
            .sslSocketFactory(tls.socketFactory, trust)
            .pingInterval(15, TimeUnit.SECONDS)
            .followRedirects(false)
            .retryOnConnectionFailure(false)
            .build()
    }

    suspend fun connect(block: suspend (WebSocket, Channel<String>) -> Unit) {
        val events = Channel<String>(32)
        val request = Request.Builder().url("wss://$address/").build()
        val socket = client.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                webSocket.send(token)
            }

            override fun onMessage(webSocket: WebSocket, text: String) {
                if (events.trySend(text).isFailure) webSocket.cancel()
            }

            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                events.close(t)
            }

            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) {
                events.close(IOException())
                webSocket.close(code, null)
            }
        })
        try {
            check(withTimeout(15_000) { events.receive() } == "ready")
            block(socket, events)
        } finally {
            socket.close(1000, null)
            events.cancel()
        }
    }
}
