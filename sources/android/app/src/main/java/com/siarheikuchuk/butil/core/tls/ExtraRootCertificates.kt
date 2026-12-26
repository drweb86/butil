package com.siarheikuchuk.butil.core.tls

import org.bouncycastle.cert.X509CertificateHolder
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter
import org.bouncycastle.jce.provider.BouncyCastleProvider
import java.security.cert.CertificateFactory
import java.security.cert.X509Certificate
import java.util.Base64

/**
 * Extra TLS trust anchors that are missing from many operating-system stores.
 * Certificates are grouped by region so later transports and regions can reuse the same bundle.
 */
internal object ExtraRootCertificates {
    private val loaded: Map<String, List<X509Certificate>> by lazy { loadIndex() }

    fun all(): List<X509Certificate> = loaded.values.flatten()

    fun forRegion(region: String): List<X509Certificate> =
        loaded[region.lowercase()].orEmpty()

    internal fun loadPem(pem: String): X509Certificate {
        val body = pem
            .replace("-----BEGIN CERTIFICATE-----", "")
            .replace("-----END CERTIFICATE-----", "")
            .replace("\\s".toRegex(), "")
        val der = Base64.getDecoder().decode(body)
        return loadDer(der)
    }

    private fun loadIndex(): Map<String, List<X509Certificate>> {
        val index = readResource("tls-roots/index.txt")
            .lineSequence()
            .map { it.trim() }
            .filter { it.isNotEmpty() && !it.startsWith("#") }
            .toList()
        if (index.isEmpty()) throw IllegalStateException("TLS root index is empty.")

        val grouped = linkedMapOf<String, MutableList<X509Certificate>>()
        for (entry in index) {
            val region = entry.substringBefore('/', missingDelimiterValue = "")
            if (region.isEmpty() || !entry.endsWith(".pem")) {
                throw IllegalStateException("Invalid TLS root index entry '$entry'.")
            }
            grouped.getOrPut(region.lowercase()) { mutableListOf() }.add(loadResource("tls-roots/$entry"))
        }
        return grouped
    }

    private fun loadResource(path: String): X509Certificate = loadPem(readResource(path))

    private fun readResource(path: String): String {
        val stream = ExtraRootCertificates::class.java.classLoader?.getResourceAsStream(path)
            ?: throw IllegalStateException("Missing TLS root resource '$path'.")
        return stream.bufferedReader(Charsets.US_ASCII).use { it.readText() }
    }

    private fun loadDer(der: ByteArray): X509Certificate {
        return try {
            CertificateFactory.getInstance("X.509").generateCertificate(der.inputStream()) as X509Certificate
        } catch (_: Exception) {
            val holder = X509CertificateHolder(der)
            JcaX509CertificateConverter().setProvider(BouncyCastleProvider()).getCertificate(holder)
        }
    }
}
