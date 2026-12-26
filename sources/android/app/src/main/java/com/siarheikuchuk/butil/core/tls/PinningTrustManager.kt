package com.siarheikuchuk.butil.core.tls

import com.siarheikuchuk.butil.core.storage.certificateMatchesHost
import java.net.Socket
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLEngine
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509ExtendedTrustManager
import javax.net.ssl.X509TrustManager

/**
 * Operating-system and extra-root trust stay first, and still require the
 * certificate to match the host. A pinned leaf is accepted even when the name
 * does not match. On autodetect the received leaf is remembered and this
 * attempt is still rejected.
 */
internal class PinningTrustManager(
    private val inner: X509TrustManager?,
    private val pin: TlsCertificatePin,
) : X509ExtendedTrustManager() {
    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) =
        inner?.checkClientTrusted(chain, authType) ?: Unit

    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?, socket: Socket?) =
        checkClientTrusted(chain, authType)

    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?, engine: SSLEngine?) =
        checkClientTrusted(chain, authType)

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) =
        check(chain, authType, host = null, socket = null, engine = null)

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?, socket: Socket?) =
        check(chain, authType, hostOf(socket), socket, engine = null)

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?, engine: SSLEngine?) =
        check(chain, authType, hostOf(engine), socket = null, engine)

    override fun getAcceptedIssuers(): Array<X509Certificate> = inner?.acceptedIssuers ?: emptyArray()

    private fun check(
        chain: Array<out X509Certificate>?,
        authType: String?,
        host: String?,
        socket: Socket?,
        engine: SSLEngine?,
    ) {
        val cert = chain?.firstOrNull() ?: throw CertificateException("Server presented no certificate.")
        if (trustedByInner(chain, authType, socket, engine) && hostnameAccepted(cert, host))
            return
        if (pin.matches(cert))
            return
        pin.rememberIfAutodetect(cert)
        throw CertificateException("Server certificate is not trusted.")
    }

    private fun hostnameAccepted(cert: X509Certificate, host: String?): Boolean {
        if (host.isNullOrBlank())
            return true
        return certificateMatchesHost(cert, host)
    }

    private fun trustedByInner(
        chain: Array<out X509Certificate>,
        authType: String?,
        socket: Socket?,
        engine: SSLEngine?,
    ): Boolean {
        val trust = inner ?: return false
        return try {
            val certificates = chain.filterIsInstance<X509Certificate>().toTypedArray()
            when {
                trust is X509ExtendedTrustManager && socket != null ->
                    trust.checkServerTrusted(certificates, authType, socket)
                trust is X509ExtendedTrustManager && engine != null ->
                    trust.checkServerTrusted(certificates, authType, engine)
                else -> trust.checkServerTrusted(certificates, authType)
            }
            true
        } catch (_: CertificateException) {
            false
        }
    }

    private fun hostOf(socket: Socket?): String? {
        val ssl = socket as? SSLSocket ?: return null
        return ssl.handshakeSession?.peerHost ?: ssl.session?.peerHost
    }

    private fun hostOf(engine: SSLEngine?): String? =
        engine?.handshakeSession?.peerHost ?: engine?.session?.peerHost
}
