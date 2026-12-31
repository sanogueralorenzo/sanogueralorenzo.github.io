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
import okhttp3.Call
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.security.MessageDigest
import java.util.UUID

internal class Host(pairing: String) {
    private val fields = pairing.trim().split(Regex("\\s+"))
    val address = fields[0]
    private val token = fields[2]
    val origin: String
    private val client: OkHttpClient

    init {
        require(fields.size == 3 && address.matches(Regex("""(?:[0-9.]+|\[[a-fA-F0-9:]+]):[0-9]{1,5}""")))
        require(Base64.decode(token, Base64.DEFAULT).size == 32)
        val bytes = Base64.decode(fields[1], Base64.DEFAULT)
        val label = MessageDigest.getInstance("SHA-256").digest(bytes).take(16).joinToString("") { "%02x".format(it) }
        origin = "https://$label.invalid"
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
            .addNetworkInterceptor { chain ->
                chain.connection()?.socket()?.tcpNoDelay = true
                chain.proceed(chain.request())
            }
            .readTimeout(100, TimeUnit.SECONDS)
            .followRedirects(false)
            .retryOnConnectionFailure(false)
            .build()
    }

    fun post(path: String, body: ByteArray = byteArrayOf(), mime: String = "application/json", shorten: Boolean = false): Call {
        val request = Request.Builder().url("https://$address/$path")
            .header("Authorization", "Bearer $token")
            .post(body.toRequestBody(mime.toMediaType()))
            .apply { if (shorten) header("X-Voice-Shorten", "1") }
            .build()
        return client.newCall(request)
    }

    fun file(path: String, range: String? = null): Call {
        require(path.startsWith("/files/"))
        return client.newCall(Request.Builder().url("https://$address$path")
            .apply { if (range != null) header("Range", range) }.build())
    }

    private fun api(body: JSONObject): JSONObject {
        val call = post("api", body.toString().encodeToByteArray())
        if (body.getString("action") == "selected") call.timeout().timeout(10, TimeUnit.SECONDS)
        return call.execute().use {
            val result = JSONObject(it.body.string())
            if (!it.isSuccessful) throw IOException(result.optString("error"))
            result
        }
    }

    fun selected(): SelectedChat {
        val result = api(JSONObject().put("action", "selected"))
        return SelectedChat(result.getString("session"), result.getString("title").ifBlank { "Untitled conversation" })
    }

    fun send(text: String, replyTo: String?): String {
        val result = api(JSONObject()
            .put("action", if (replyTo == null) "delegate" else "reply")
            .put("session", replyTo)
            .put("text", text)
            .put("request", UUID.randomUUID()))
        return replyTo ?: result.opt("session") as? String ?: throw IOException("Include a task after the command.")
    }
}

internal data class SelectedChat(val session: String, val title: String)
