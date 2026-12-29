package com.sanogueralorenzo.voice.account

import android.util.Base64
import com.sanogueralorenzo.voice.network.Http
import java.math.BigInteger
import java.security.KeyFactory
import java.security.Signature
import java.security.spec.RSAPublicKeySpec
import okhttp3.Request
import org.json.JSONObject

internal const val ISSUER = "https://auth.openai.com"

internal suspend fun verifyIdentity(token: String, client: String, nonce: String): JSONObject {
    fun decode(value: String) = Base64.decode(value, Base64.URL_SAFE or Base64.NO_WRAP)
    val parts = token.split('.')
    require(parts.size == 3)
    val header = JSONObject(decode(parts[0]).decodeToString())
    require(header.getString("alg") == "RS256")
    val request = Request.Builder().url("$ISSUER/.well-known/jwks.json").build()
    val keys = Http.request(request) { JSONObject(it.body!!.string()).getJSONArray("keys") }
    val key = (0 until keys.length()).map(keys::getJSONObject).first {
        it.getString("kid") == header.getString("kid") && it.getString("kty") == "RSA"
    }
    val spec = RSAPublicKeySpec(BigInteger(1, decode(key.getString("n"))), BigInteger(1, decode(key.getString("e"))))
    val verifier = Signature.getInstance("SHA256withRSA")
    verifier.initVerify(KeyFactory.getInstance("RSA").generatePublic(spec))
    verifier.update("${parts[0]}.${parts[1]}".encodeToByteArray())
    require(verifier.verify(decode(parts[2])))
    val claims = JSONObject(decode(parts[1]).decodeToString())
    val audiences = claims.optJSONArray("aud")
    require(claims.getString("iss") == ISSUER && claims.getString("nonce") == nonce)
    require(claims.getLong("exp") > System.currentTimeMillis() / 1000)
    require(claims.getString("sub").isNotBlank())
    require(if (audiences == null) claims.getString("aud") == client else {
        (0 until audiences.length()).any { audiences.getString(it) == client }
    })
    if (claims.has("azp") || (audiences?.length() ?: 0) > 1) require(claims.getString("azp") == client)
    return claims
}
