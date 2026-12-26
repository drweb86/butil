package com.siarheikuchuk.butil.core.tls

import org.bouncycastle.asn1.x500.X500Name
import org.bouncycastle.asn1.x509.Extension
import org.bouncycastle.asn1.x509.GeneralName
import org.bouncycastle.asn1.x509.GeneralNames
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter
import org.bouncycastle.cert.jcajce.JcaX509v3CertificateBuilder
import org.bouncycastle.operator.jcajce.JcaContentSignerBuilder
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigInteger
import java.security.KeyPairGenerator
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.Date
import javax.net.ssl.X509TrustManager

class HttpCertificatePinTest {
    private val serverCert = certificate("nas.example.com")
    private val otherCert = certificate("other.example.com")

    @Test
    fun pinnedCertificate_IsAcceptedWithoutHostnameMatch() {
        var stored = hex(serverCert)
        val pin = TlsCertificatePin({ stored }, { stored = it }, autodetect = false)
        val trust = PinningTrustManager(RejectingTrustManager(), pin)
        trust.checkServerTrusted(arrayOf(serverCert), "RSA")
        assertEquals(hex(serverCert), stored)
    }

    @Test
    fun autodetect_RemembersLeafAndRejects() {
        var stored = ""
        val pin = TlsCertificatePin({ stored }, { stored = it }, autodetect = true)
        val trust = PinningTrustManager(RejectingTrustManager(), pin)
        try {
            trust.checkServerTrusted(arrayOf(serverCert), "RSA")
            throw AssertionError("Untrusted certificate was accepted.")
        } catch (_: CertificateException) {
        }
        assertEquals(hex(serverCert), stored)
    }

    @Test
    fun differentCertificate_IsRejectedWhenPinDoesNotMatch() {
        val pin = TlsCertificatePin({ hex(serverCert) }, { }, autodetect = false)
        val trust = PinningTrustManager(RejectingTrustManager(), pin)
        try {
            trust.checkServerTrusted(arrayOf(otherCert), "RSA")
            throw AssertionError("Different certificate was accepted.")
        } catch (_: CertificateException) {
        }
        assertFalse(pin.matches(otherCert))
        assertTrue(pin.matches(serverCert))
    }

    private fun hex(certificate: X509Certificate): String =
        certificate.encoded.joinToString("") { "%02X".format(it) }

    private fun certificate(dnsName: String): X509Certificate {
        val keyPair = KeyPairGenerator.getInstance("RSA").apply { initialize(2048) }.generateKeyPair()
        val now = Date()
        val until = Date(now.time + 86_400_000L)
        val name = X500Name("CN=$dnsName")
        val builder = JcaX509v3CertificateBuilder(name, BigInteger.ONE, now, until, name, keyPair.public)
        builder.addExtension(Extension.subjectAlternativeName, false, GeneralNames(GeneralName(GeneralName.dNSName, dnsName)))
        val signer = JcaContentSignerBuilder("SHA256withRSA").build(keyPair.private)
        return JcaX509CertificateConverter().getCertificate(builder.build(signer))
    }
}

private class RejectingTrustManager : X509TrustManager {
    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        throw CertificateException("untrusted")
    }

    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
}
