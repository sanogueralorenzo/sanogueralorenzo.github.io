package remote

import io.ktor.client.engine.okhttp.OkHttp
import java.io.ByteArrayInputStream
import java.security.KeyStore
import java.security.cert.CertificateFactory
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManagerFactory
import javax.net.ssl.X509TrustManager
import kotlin.io.encoding.Base64
import okhttp3.ConnectionPool

fun transport(certificate: String) = OkHttp.create {
    config {
        connectionPool(ConnectionPool(5, 4, TimeUnit.SECONDS))
        retryOnConnectionFailure(false)
        readTimeout(65, TimeUnit.SECONDS)
        followRedirects(false)
        if (certificate.isNotEmpty()) {
            val bytes = Base64.UrlSafe.withPadding(Base64.PaddingOption.ABSENT_OPTIONAL).decode(certificate)
            val cert = CertificateFactory.getInstance("X.509").generateCertificate(ByteArrayInputStream(bytes))
            val store = KeyStore.getInstance(KeyStore.getDefaultType())
            store.load(null)
            store.setCertificateEntry("host", cert)
            val factory = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm())
            factory.init(store)
            val trust = factory.trustManagers.filterIsInstance<X509TrustManager>().single()
            val tls = SSLContext.getInstance("TLS")
            tls.init(null, arrayOf(trust), null)
            sslSocketFactory(tls.socketFactory, trust)
        }
    }
}
