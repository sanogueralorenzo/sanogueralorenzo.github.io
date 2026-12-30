package com.sanogueralorenzo.voice.account

import android.content.Context
import com.sanogueralorenzo.voice.network.Http
import com.sanogueralorenzo.voice.network.HttpError
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.Inject
import dev.zacsweers.metro.SingleIn
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.Request
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject

private fun JSONObject.requestBody() = toString().toRequestBody("application/json".toMediaType())

internal suspend fun exchange(body: RequestBody): JSONObject {
    val request = Request.Builder().url("$ISSUER/oauth/token").post(body).build()
    val tokens = Http.request(request) { JSONObject(it.body!!.string()) }
    require(tokens.getString("access_token").isNotBlank())
    require(tokens.optString("token_type", "Bearer").equals("Bearer", ignoreCase = true))
    val lifetime = tokens.optLong("expires_in", 3600)
    return tokens.put("expires", System.currentTimeMillis() + lifetime * 1000)
}

internal class Authorization(val token: String, val workspace: String)

data class AccountState(val active: String? = null, val saved: List<String> = emptyList())

@Inject
@SingleIn(AppScope::class)
class ChatGptAccount(private val context: Context) {
    private val store by lazy { CredentialStore(context) }
    private val lock = Mutex()
    private val current = MutableStateFlow(AccountState())
    val state = current.asStateFlow()

    suspend fun restore() = withContext(Dispatchers.IO) {
        lock.withLock { publish(store.load()) }
    }

    suspend fun signIn(index: Int?) = withContext(Dispatchers.IO) {
        lock.withLock {
            val data = store.load()
            check(!data.has("active"))
            val accounts = data.getJSONArray("accounts")
            val account = index?.let(accounts::getJSONObject) ?: JSONObject()
            withTimeout(300_000) { authorize(context, account) }
            check(account.getJSONObject("tokens").getString("refresh_token").isNotBlank())
            val selected = index ?: accounts.length()
            accounts.put(selected, account)
            save(data.put("active", selected))
        }
    }

    suspend fun signOut(): Boolean = withContext(Dispatchers.IO) {
        lock.withLock {
            val data = store.load()
            val account = data.activeAccount() ?: return@withLock true
            val refresh = account.optJSONObject("tokens")?.optString("refresh_token")
            current.value = current.value.copy(active = null)
            try {
                if (refresh.isNullOrBlank()) return@withLock true
                val body = JSONObject().put("client_id", CODEX_CLIENT)
                    .put("token", refresh).put("token_type_hint", "refresh_token")
                val request = Request.Builder().url("$ISSUER/oauth/revoke").post(body.requestBody()).build()
                for (attempt in 0..1) {
                    try {
                        withTimeout(5000) { Http.request(request) { Unit } }
                        return@withLock true
                    } catch (error: Exception) {
                        if (error is HttpError && error.status < 500) break
                        if (attempt == 0) delay(500)
                    }
                }
                false
            } finally {
                clearSession(data)
            }
        }
    }

    internal suspend fun authorization(rejected: Authorization? = null): Authorization = withContext(Dispatchers.IO) {
        lock.withLock {
            val data = store.load()
            val account = data.activeAccount() ?: throw SignInError("Sign in to ChatGPT in Voice.")
            val tokens = account.getJSONObject("tokens")
            val access = tokens.getString("access_token")
            val workspace = account.optString("workspace")
            if (rejected != null && rejected.workspace != workspace) throw SignInError("Account changed. Try again.")
            if (access != rejected?.token && tokens.getLong("expires") > System.currentTimeMillis() + 60_000) {
                return@withLock Authorization(access, workspace)
            }
            withContext(NonCancellable) {
                val updated = try {
                    exchange(JSONObject().put("client_id", CODEX_CLIENT)
                        .put("grant_type", "refresh_token")
                        .put("refresh_token", tokens.getString("refresh_token")).requestBody())
                } catch (error: HttpError) {
                    if (error.status !in listOf(400, 401, 403)) throw error
                    clearSession(data)
                    throw SignInError("Sign in to ChatGPT again in Voice.")
                }
                if (updated.optString("refresh_token").isBlank()) {
                    updated.put("refresh_token", tokens.getString("refresh_token"))
                }
                account.put("tokens", updated)
                save(data)
                Authorization(updated.getString("access_token"), workspace)
            }
        }
    }

    private fun JSONObject.activeAccount() = getJSONArray("accounts").optJSONObject(optInt("active", -1))

    private fun clearSession(data: JSONObject) {
        data.activeAccount()?.remove("tokens")
        data.remove("active")
        save(data)
    }

    private fun save(data: JSONObject) {
        store.save(data)
        publish(data)
    }

    private fun publish(data: JSONObject) {
        val accounts = data.getJSONArray("accounts")
        val emails = (0 until accounts.length()).map { accounts.getJSONObject(it).getString("email") }
        val labels = emails.mapIndexed { index, email ->
            if (emails.count { it == email } > 1) "$email · ${index + 1}" else email
        }
        current.value = AccountState(labels.getOrNull(data.optInt("active", -1)), labels)
    }
}
