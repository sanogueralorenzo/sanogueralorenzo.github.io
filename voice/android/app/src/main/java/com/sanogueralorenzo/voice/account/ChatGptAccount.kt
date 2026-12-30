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
import okhttp3.FormBody
import okhttp3.Request
import org.json.JSONObject

internal suspend fun exchange(client: String, form: FormBody.Builder): JSONObject {
    val request = Request.Builder().url("$ISSUER/api/accounts/oauth/token")
        .post(form.add("client_id", client).add("resource", RESOURCE).build()).build()
    val tokens = Http.request(request) { JSONObject(it.body!!.string()) }
    require(tokens.getString("access_token").isNotBlank())
    require(tokens.getString("token_type").equals("Bearer", ignoreCase = true))
    return tokens.put("expires", System.currentTimeMillis() + tokens.getLong("expires_in") * 1000)
}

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
            val tokens = withTimeout(300_000) {
                authorize(context, data.getString("host"), account).getJSONObject("tokens")
            }
            checkScope(tokens)
            check(tokens.getString("refresh_token").isNotBlank())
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
                val request = Request.Builder().url("$ISSUER/api/accounts/oauth/revoke")
                    .post(FormBody.Builder()
                        .add("client_id", account.getString("client"))
                        .add("token", refresh)
                        .add("token_type_hint", "refresh_token").build()).build()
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

    internal suspend fun accessToken(rejected: String? = null): String = withContext(Dispatchers.IO) {
        lock.withLock {
            val data = store.load()
            val account = data.activeAccount() ?: throw SignInError("Sign in to ChatGPT in Voice.")
            val tokens = account.getJSONObject("tokens")
            val access = tokens.getString("access_token")
            if (access != rejected && tokens.getLong("expires") > System.currentTimeMillis() + 60_000) {
                return@withLock access
            }
            withContext(NonCancellable) {
                val updated = try {
                    exchange(account.getString("client"), FormBody.Builder()
                        .add("grant_type", "refresh_token")
                        .add("refresh_token", tokens.getString("refresh_token")))
                } catch (error: HttpError) {
                    if (error.status !in listOf(400, 401, 403)) throw error
                    clearSession(data)
                    throw SignInError("Sign in to ChatGPT again in Voice.")
                }
                for (key in listOf("refresh_token", "scope", "id_token")) {
                    if (!updated.has(key)) updated.put(key, tokens.getString(key))
                }
                try {
                    checkScope(updated)
                } catch (error: SignInError) {
                    clearSession(data)
                    throw error
                }
                account.put("tokens", updated)
                save(data)
                updated.getString("access_token")
            }
        }
    }

    private fun checkScope(tokens: JSONObject) {
        if (PLAN_SCOPE !in tokens.optString("scope").split(" ")) {
            throw SignInError("Allow ChatGPT plan usage when signing in.")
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
