package com.sanogueralorenzo.voice.account

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.util.Base64
import androidx.core.net.toUri
import com.sanogueralorenzo.voice.network.withVoiceTrafficTag
import java.io.IOException
import java.net.BindException
import java.net.InetAddress
import java.net.ServerSocket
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

internal const val CODEX_CLIENT = "app_EMoamEEZ73f0CkXaXp7hrann"
internal const val ORIGINATOR = "voice_android"

internal class SignInError(val reason: String) : Exception()

internal suspend fun authorize(context: Context, account: JSONObject) {
    val random = SecureRandom()
    fun encode(bytes: ByteArray) = Base64.encodeToString(bytes, Base64.URL_SAFE or Base64.NO_WRAP or Base64.NO_PADDING)
    fun secret() = encode(ByteArray(32).also(random::nextBytes))
    val state = secret()
    val nonce = secret()
    val verifier = secret()
    val server = try {
        withVoiceTrafficTag { ServerSocket(1455, 4, InetAddress.getByName("127.0.0.1")) }
    } catch (_: BindException) {
        throw SignInError("The Codex sign-in port is busy. Close any other sign-in and try again.")
    }
    val (redirect, callback) = server.use { listener ->
        val redirect = "http://127.0.0.1:${listener.localPort}/auth/callback"
        val uri = "$ISSUER/oauth/authorize".toUri().buildUpon()
            .appendQueryParameter("client_id", CODEX_CLIENT)
            .appendQueryParameter("originator", ORIGINATOR)
            .appendQueryParameter("codex_cli_simplified_flow", "true")
            .appendQueryParameter("id_token_add_organizations", "true")
            .apply {
                account.optString("email").takeIf { '@' in it }?.let { appendQueryParameter("login_hint", it) }
            }
            .appendQueryParameter("response_type", "code")
            .appendQueryParameter("redirect_uri", redirect)
            .appendQueryParameter("scope", "openid profile email offline_access")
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
    val tokens = exchange(FormBody.Builder()
        .add("client_id", CODEX_CLIENT)
        .add("grant_type", "authorization_code")
        .add("code", requireNotNull(callback.getQueryParameter("code")))
        .add("code_verifier", verifier)
        .add("redirect_uri", redirect).build())
    val identity = verifyIdentity(tokens.getString("id_token"), CODEX_CLIENT, nonce)
    val subject = identity.getString("sub")
    if (account.has("subject") && account.getString("subject") != subject) {
        throw SignInError("Select the same ChatGPT account or choose Use another account.")
    }
    account.put("subject", subject)
        .put("email", identity.optString("email", "ChatGPT"))
        .put("workspace", identity.optJSONObject("https://api.openai.com/auth")?.optString("chatgpt_account_id"))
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
