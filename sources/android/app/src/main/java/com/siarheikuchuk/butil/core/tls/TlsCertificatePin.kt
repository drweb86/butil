package com.siarheikuchuk.butil.core.tls

import java.security.cert.X509Certificate

/**
 * Exact leaf-certificate pin. The stored value is the DER bytes as hex,
 * matching the FTPS trusted-certificate field.
 */
internal class TlsCertificatePin(
    private val trustedCertificate: () -> String,
    private val remember: (String) -> Unit,
    private val autodetect: Boolean,
) {
    fun hex(certificate: X509Certificate): String =
        certificate.encoded.joinToString("") { "%02X".format(it) }

    fun matches(certificate: X509Certificate): Boolean =
        trustedCertificate().equals(hex(certificate), ignoreCase = true)

    fun rememberIfAutodetect(certificate: X509Certificate) {
        if (autodetect) remember(hex(certificate))
    }
}
