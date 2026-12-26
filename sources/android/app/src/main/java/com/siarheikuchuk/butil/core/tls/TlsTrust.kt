package com.siarheikuchuk.butil.core.tls

import java.net.HttpURLConnection
import java.security.KeyStore
import java.security.cert.X509Certificate
import javax.net.ssl.HostnameVerifier
import javax.net.ssl.HttpsURLConnection
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocketFactory
import javax.net.ssl.TrustManagerFactory
import javax.net.ssl.X509TrustManager

/**
 * Shared TLS trust for transports. The operating-system anchors stay in place,
 * and bundled extra roots are added so any transport can reuse the same store.
 */
internal object TlsTrust {
    fun systemTrustManager(): X509TrustManager? {
        val factory = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm())
        factory.init(null as KeyStore?)
        return factory.trustManagers.filterIsInstance<X509TrustManager>().firstOrNull()
    }

    fun trustManager(): X509TrustManager? =
        trustManagerWithExtraRoots(ExtraRootCertificates.all()) ?: systemTrustManager()

    fun sslSocketFactory(): SSLSocketFactory = sslSocketFactory(pin = null)

    fun sslSocketFactory(pin: TlsCertificatePin?): SSLSocketFactory {
        val trust = if (pin == null) {
            trustManager() ?: return SSLSocketFactory.getDefault() as SSLSocketFactory
        } else {
            PinningTrustManager(trustManager(), pin)
        }
        return SSLContext.getInstance("TLS").apply {
            init(null, arrayOf(trust), null)
        }.socketFactory
    }

    fun apply(connection: HttpURLConnection) = apply(connection, pin = null)

    fun apply(connection: HttpURLConnection, pin: TlsCertificatePin?) {
        val https = connection as? HttpsURLConnection ?: return
        https.sslSocketFactory = sslSocketFactory(pin)
        if (pin == null) return
        val defaultVerifier = HttpsURLConnection.getDefaultHostnameVerifier()
        https.hostnameVerifier = HostnameVerifier { hostname, session ->
            val cert = session.peerCertificates.firstOrNull() as? X509Certificate
            if (cert != null && pin.matches(cert)) true
            else defaultVerifier.verify(hostname, session)
        }
    }

    fun trustManagerWithExtraRoots(extraRoots: List<X509Certificate>): X509TrustManager? {
        val system = systemTrustManager()
        if (extraRoots.isEmpty()) return system

        val combined = buildTrustManager(system?.acceptedIssuers.orEmpty().toList() + extraRoots)
        if (combined != null) return combined

        // Some platforms cannot load GOST or SM2 anchors into the default PKIX store.
        // Keep RSA and ECDSA extra roots, which cover ordinary TLS servers.
        val supported = extraRoots.filter(::isSupportedTlsAnchor)
        if (supported.size != extraRoots.size) {
            val withoutUnsupported = buildTrustManager(system?.acceptedIssuers.orEmpty().toList() + supported)
            if (withoutUnsupported != null) return withoutUnsupported
        }
        return system
    }

    private fun buildTrustManager(certificates: List<X509Certificate>): X509TrustManager? {
        return try {
            val keyStore = KeyStore.getInstance(KeyStore.getDefaultType())
            keyStore.load(null, null)
            certificates.forEachIndexed { index, certificate ->
                keyStore.setCertificateEntry("ca-$index", certificate)
            }
            val factory = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm())
            factory.init(keyStore)
            factory.trustManagers.filterIsInstance<X509TrustManager>().firstOrNull()
        } catch (_: Exception) {
            null
        }
    }

    private fun isSupportedTlsAnchor(certificate: X509Certificate): Boolean {
        if (certificate.sigAlgOID.startsWith("1.2.156.10197."))
            return false
        val algorithm = certificate.publicKey.algorithm
        return algorithm.equals("RSA", ignoreCase = true) ||
            algorithm.equals("EC", ignoreCase = true) ||
            algorithm.equals("ECDSA", ignoreCase = true)
    }
}
