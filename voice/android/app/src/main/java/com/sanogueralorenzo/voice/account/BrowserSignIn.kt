package com.sanogueralorenzo.voice.account

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.util.Base64
import androidx.core.net.toUri
import com.sanogueralorenzo.voice.network.withVoiceTrafficTag
import java.net.InetAddress
import java.net.ServerSocket
import java.io.IOException
import java.security.MessageDigest
import java.security.SecureRandom
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext
import okhttp3.FormBody
import okio.buffer
import okio.source
import org.json.JSONObject

internal const val RESOURCE = "https://api.openai.com/v1"
internal const val PLAN_SCOPE = "chatgpt.tokens.use.direct"

internal class SignInError(val reason: String) : Exception()

internal suspend fun authorize(context: Context, host: String, account: JSONObject): JSONObject {
    val random = SecureRandom()
    fun encode(bytes: ByteArray) = Base64.encodeToString(bytes, Base64.URL_SAFE or Base64.NO_WRAP or Base64.NO_PADDING)
    fun secret() = encode(ByteArray(32).also(random::nextBytes))
    val state = secret()
    val nonce = secret()
    val verifier = secret()
    val previous = account.optString("client")
    val server = withVoiceTrafficTag { ServerSocket(0, 4, InetAddress.getByName("127.0.0.1")) }
    val (redirect, callback) = server.use { listener ->
        val redirect = "http://127.0.0.1:${listener.localPort}/auth/callback"
        val uri = "$ISSUER/api/accounts/authorize".toUri().buildUpon()
            .appendQueryParameter("client_id", previous.ifBlank { "dynamic_agent_client" })
            .apply {
                if (previous.isBlank()) appendQueryParameter("agent_name_hint", "Voice")
                else account.optString("email").takeIf { '@' in it }?.let { appendQueryParameter("login_hint", it) }
            }
            .appendQueryParameter("ext_agent_host_id", host)
            .appendQueryParameter("response_type", "code")
            .appendQueryParameter("redirect_uri", redirect)
            .appendQueryParameter("scope", "openid profile email offline_access resource.invoke $PLAN_SCOPE")
            .appendQueryParameter("resource", RESOURCE)
            .appendQueryParameter("state", state)
            .appendQueryParameter("nonce", nonce)
            .appendQueryParameter("code_challenge_method", "S256")
            .appendQueryParameter("code_challenge", encode(MessageDigest.getInstance("SHA-256").digest(verifier.toByteArray())))
            .build()
        withContext(Dispatchers.Main) {
            context.startActivity(Intent(Intent.ACTION_VIEW, uri).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        }
        redirect to listener.callback(state)
    }
    if (callback.getQueryParameter("error") != null) throw SignInError("ChatGPT sign-in was declined.")
    val client = callback.getQueryParameter("client_id") ?: previous
    require(client.isNotBlank() && client != "dynamic_agent_client" && (previous.isEmpty() || previous == client))
    val tokens = exchange(client, FormBody.Builder()
        .add("grant_type", "authorization_code")
        .add("code", requireNotNull(callback.getQueryParameter("code")))
        .add("code_verifier", verifier)
        .add("redirect_uri", redirect))
    val identity = verifyIdentity(tokens.getString("id_token"), client, nonce)
    val subject = identity.getString("sub")
    require(previous.isBlank() || account.getString("subject") == subject)
    return account.put("client", client).put("subject", subject)
        .put("email", identity.optString("email", "ChatGPT"))
        .put("tokens", tokens)
}

private suspend fun ServerSocket.callback(state: String): Uri {
    soTimeout = 500
    while (true) {
        currentCoroutineContext().ensureActive()
        try {
            withVoiceTrafficTag { accept() }.use { socket ->
                socket.soTimeout = 2000
                val line = socket.source().buffer().readUtf8LineStrict(16384)
                if (!line.startsWith("GET /auth/callback?")) return@use
                val uri = line.substringAfter(' ').substringBefore(' ').toUri()
                if (uri.getQueryParameter("state") != state) return@use
                val message = "Return to Voice to finish signing in. You can close this tab."
                val response = "HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                    "Cache-Control: no-store\r\nConnection: close\r\nContent-Length: ${message.length}\r\n\r\n$message"
                socket.getOutputStream().write(response.toByteArray())
                return uri
            }
        } catch (_: IOException) {
            continue
        }
    }
}
