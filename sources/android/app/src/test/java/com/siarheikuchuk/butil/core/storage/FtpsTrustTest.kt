package com.siarheikuchuk.butil.core.storage

import org.bouncycastle.asn1.x500.X500Name
import org.bouncycastle.asn1.x509.Extension
import org.bouncycastle.asn1.x509.GeneralName
import org.bouncycastle.asn1.x509.GeneralNames
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter
import org.bouncycastle.cert.jcajce.JcaX509v3CertificateBuilder
import org.bouncycastle.operator.jcajce.JcaContentSignerBuilder
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigInteger
import java.security.KeyPairGenerator
import java.security.Principal
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.Date
import javax.net.ssl.SSLSession
import javax.net.ssl.SSLSessionContext
import javax.net.ssl.X509TrustManager
import javax.security.auth.x500.X500Principal

class FtpsTrustTest {
    private val serverCert = certificate("nas.example.com")
    private val otherCert = certificate("other.example.com")
    private val system = AcceptingTrustManager(serverCert)

    @Test
    fun hostname_MatchesConfiguredDnsName() {
        assertTrue(ftpsHostnameMatches("nas.example.com", session("203.0.113.10", serverCert)))
        assertFalse(ftpsHostnameMatches("nas.example.com", session("203.0.113.10", otherCert)))
        assertFalse(ftpsHostnameMatches("nas.example.com", null))
        assertTrue(certificateMatchesHost(certificate("*.example.com"), "nas.example.com"))
        assertFalse(certificateMatchesHost(certificate("*.example.com"), "example.com"))
        assertFalse(certificateMatchesHost(certificate("*.example.com"), "a.b.example.com"))
        assertTrue(certificateMatchesHost(certificate("192.168.1.10"), "192.168.1.10"))
        assertFalse(certificateMatchesHost(serverCert, "192.168.1.10"))
    }

    @Test
    fun systemTrustedCertificate_RequiresHostnameMatch() {
        val settings = FtpsSettings(host = "nas.example.com")
        checkFtpsServerCertificate(
            arrayOf(serverCert),
            "RSA",
            settings,
            autodetect = false,
            system,
            session("nas.example.com", serverCert),
        )
        assertThrows(CertificateException::class.java) {
            checkFtpsServerCertificate(
                arrayOf(serverCert),
                "RSA",
                FtpsSettings(host = "other.example.com"),
                autodetect = false,
                system,
                session("other.example.com", serverCert),
            )
        }
    }

    @Test
    fun systemTrustedCertificate_WithoutSession_IsRejected() {
        val settings = FtpsSettings(host = "nas.example.com")
        assertThrows(CertificateException::class.java) {
            checkFtpsServerCertificate(
                arrayOf(serverCert),
                "RSA",
                settings,
                autodetect = false,
                system,
                session = null,
            )
        }
    }

    @Test
    fun pinnedCertificate_IsAcceptedWhenHostnameDoesNotMatch() {
        val settings = FtpsSettings(
            host = "192.168.1.10",
            trustedCertificate = hex(serverCert),
        )
        checkFtpsServerCertificate(
            arrayOf(serverCert),
            "RSA",
            settings,
            autodetect = false,
            system = RejectingTrustManager,
            session("192.168.1.10", serverCert),
        )
    }

    @Test
    fun pinnedCertificate_DoesNotAcceptDifferentSystemTrustedCertificate() {
        val settings = FtpsSettings(
            host = "nas.example.com",
            trustedCertificate = hex(serverCert),
        )
        val attacker = AcceptingTrustManager(otherCert)
        assertThrows(CertificateException::class.java) {
            checkFtpsServerCertificate(
                arrayOf(otherCert),
                "RSA",
                settings,
                autodetect = false,
                attacker,
                session("other.example.com", otherCert),
            )
        }
    }

    @Test
    fun autodetect_StoresRejectedCertificate() {
        val settings = FtpsSettings(host = "other.example.com")
        assertThrows(CertificateException::class.java) {
            checkFtpsServerCertificate(
                arrayOf(serverCert),
                "RSA",
                settings,
                autodetect = true,
                system,
                session("other.example.com", serverCert),
            )
        }
        assertEquals(hex(serverCert), settings.trustedCertificate)
    }

    private fun hex(cert: X509Certificate): String =
        cert.encoded.joinToString("") { "%02X".format(it) }

    private fun certificate(dnsName: String): X509Certificate {
        val keys = KeyPairGenerator.getInstance("RSA").apply { initialize(2048) }.generateKeyPair()
        val now = Date()
        val until = Date(now.time + 86_400_000L)
        val name = X500Name("CN=$dnsName")
        val builder = JcaX509v3CertificateBuilder(name, BigInteger.ONE, now, until, name, keys.public)
        val san = if (dnsName.contains(':') || dnsName.matches(Regex("""\d{1,3}(\.\d{1,3}){3}"""))) {
            GeneralName(GeneralName.iPAddress, dnsName)
        } else {
            GeneralName(GeneralName.dNSName, dnsName)
        }
        builder.addExtension(Extension.subjectAlternativeName, false, GeneralNames(san))
        val signer = JcaContentSignerBuilder("SHA256withRSA").build(keys.private)
        return JcaX509CertificateConverter().getCertificate(builder.build(signer))
    }

    private fun session(peerHost: String, cert: X509Certificate): SSLSession = FakeSslSession(peerHost, cert)
}

private class AcceptingTrustManager(
    private val trusted: X509Certificate,
) : X509TrustManager {
    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        val presented = chain?.firstOrNull() ?: throw CertificateException("missing")
        if (!presented.encoded.contentEquals(trusted.encoded)) throw CertificateException("untrusted")
    }

    override fun getAcceptedIssuers(): Array<X509Certificate> = arrayOf(trusted)
}

private object RejectingTrustManager : X509TrustManager {
    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        throw CertificateException("untrusted")
    }

    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
}

private class FakeSslSession(
    private val peerHost: String,
    private val cert: X509Certificate,
) : SSLSession {
    override fun getId(): ByteArray = byteArrayOf(1)
    override fun getSessionContext(): SSLSessionContext? = null
    override fun getCreationTime(): Long = 0
    override fun getLastAccessedTime(): Long = 0
    override fun invalidate() = Unit
    override fun isValid(): Boolean = true
    override fun putValue(name: String?, value: Any?) = Unit
    override fun getValue(name: String?): Any? = null
    override fun removeValue(name: String?) = Unit
    override fun getValueNames(): Array<String> = emptyArray()
    override fun getPeerCertificates(): Array<java.security.cert.Certificate> = arrayOf(cert)
    override fun getLocalCertificates(): Array<java.security.cert.Certificate>? = null
    override fun getPeerCertificateChain(): Array<javax.security.cert.X509Certificate> = emptyArray()
    override fun getPeerPrincipal(): Principal = X500Principal(cert.subjectX500Principal.name)
    override fun getLocalPrincipal(): Principal? = null
    override fun getCipherSuite(): String = "TLS_AES_128_GCM_SHA256"
    override fun getProtocol(): String = "TLSv1.3"
    override fun getPeerHost(): String = peerHost
    override fun getPeerPort(): Int = 21
    override fun getPacketBufferSize(): Int = 16_384
    override fun getApplicationBufferSize(): Int = 16_384
}
