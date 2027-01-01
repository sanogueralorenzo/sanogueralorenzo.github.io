package com.sanogueralorenzo.voice.account

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject

internal class CredentialStore(context: Context) {
    private val file = EncryptedFile(context, "account", "voice.chatgpt")

    fun load(): JSONObject {
        val record = JSONObject(file.read() ?: return emptyAccount())
        return if (record.optString("client") == CODEX_CLIENT) record else emptyAccount()
    }

    private fun emptyAccount() = JSONObject().put("client", CODEX_CLIENT).put("accounts", JSONArray())

    fun clear() = file.clear()

    fun save(record: JSONObject) = file.write(record.toString())
}
