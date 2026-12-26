package com.siarheikuchuk.butil.core.tls

import org.bouncycastle.asn1.x500.X500Name
import org.bouncycastle.asn1.x509.BasicConstraints
import org.bouncycastle.asn1.x509.Extension
import org.bouncycastle.asn1.x509.GeneralName
import org.bouncycastle.asn1.x509.GeneralNames
import org.bouncycastle.asn1.x509.KeyUsage
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter
import org.bouncycastle.cert.jcajce.JcaX509v3CertificateBuilder
import org.bouncycastle.operator.jcajce.JcaContentSignerBuilder
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigInteger
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.Date

class ExtraRootTrustTest {
    @Test
    fun bundledRussiaRoots_HaveExpectedFingerprints() {
        val russia = ExtraRootCertificates.forRegion("russia")
        assertEquals(4, russia.size)
        assertEquals(
            setOf(
                "D26D2D0231B7C39F92CC738512BA54103519E4405D68B5BD703E9788CA8ECF31",
                "5B51DB721B7C34958ED7432AE917A91297DD37508B2CAE4F858FFBAC6BC525EF",
                "0A3C804ACF2E70223E222D6599EB788DCCA3EECCF7F2667CB371C178AD07DB51",
                "664B2C6F7702EBF332098788BCFF73044EA839BC450648164FC48D7CF2564A9E",
            ),
            russia.map(::sha256).toSet(),
        )
    }

    @Test
    fun combinedTrustManager_IncludesBundledRussiaRoots() {
        val trust = TlsTrust.trustManager()
            ?: throw AssertionError("Combined trust manager was not created.")
        val accepted = trust.acceptedIssuers.map(::sha256).toSet()
        ExtraRootCertificates.forRegion("russia")
            .filter { algorithm ->
                val name = algorithm.publicKey.algorithm
                name.equals("RSA", ignoreCase = true) || name.equals("EC", ignoreCase = true)
            }
            .forEach { certificate ->
                assertTrue(accepted.contains(sha256(certificate)))
            }
    }

    @Test
    fun extraRoots_AcceptChainIssuedByBundledStyleRoot() {
        val authorityKeys = rsaKeys()
        val authority = certificate("CN=BUtil Extra Root", authorityKeys, authorityKeys, dnsName = null, ca = true)
        val leafKeys = rsaKeys()
        val leaf = certificate("CN=nas.example.com", leafKeys, authorityKeys, dnsName = "nas.example.com", ca = false, issuer = authority)

        val trust = TlsTrust.trustManagerWithExtraRoots(listOf(authority))
            ?: throw AssertionError("Combined trust manager was not created.")
        trust.checkServerTrusted(arrayOf(leaf, authority), "RSA")
        assertTrue(trust.acceptedIssuers.any { it.encoded.contentEquals(authority.encoded) })
    }

    @Test
    fun extraRoots_RejectUnrelatedCertificate() {
        val authorityKeys = rsaKeys()
        val authority = certificate("CN=BUtil Extra Root", authorityKeys, authorityKeys, dnsName = null, ca = true)
        val otherKeys = rsaKeys()
        val other = certificate("CN=other.example.com", otherKeys, otherKeys, dnsName = "other.example.com", ca = false)

        val trust = TlsTrust.trustManagerWithExtraRoots(listOf(authority))
            ?: throw AssertionError("Combined trust manager was not created.")
        try {
            trust.checkServerTrusted(arrayOf(other), "RSA")
            throw AssertionError("Unrelated certificate was accepted.")
        } catch (_: CertificateException) {
        }
    }

    private fun sha256(certificate: X509Certificate): String =
        MessageDigest.getInstance("SHA-256").digest(certificate.encoded).joinToString("") { "%02X".format(it) }

    private fun rsaKeys(): KeyPair =
        KeyPairGenerator.getInstance("RSA").apply { initialize(2048) }.generateKeyPair()

    private fun certificate(
        subject: String,
        subjectKeys: KeyPair,
        issuerKeys: KeyPair,
        dnsName: String?,
        ca: Boolean,
        issuer: X509Certificate? = null,
    ): X509Certificate {
        val now = Date()
        val until = Date(now.time + 86_400_000L)
        val issuerName = issuer?.let { X500Name(it.subjectX500Principal.name) } ?: X500Name(subject)
        val builder = JcaX509v3CertificateBuilder(
            issuerName,
            BigInteger.valueOf(System.nanoTime()),
            now,
            until,
            X500Name(subject),
            subjectKeys.public,
        )
        builder.addExtension(Extension.basicConstraints, true, BasicConstraints(ca))
        builder.addExtension(
            Extension.keyUsage,
            true,
            if (ca) KeyUsage(KeyUsage.keyCertSign or KeyUsage.cRLSign)
            else KeyUsage(KeyUsage.digitalSignature or KeyUsage.keyEncipherment),
        )
        if (dnsName != null) {
            builder.addExtension(
                Extension.subjectAlternativeName,
                false,
                GeneralNames(GeneralName(GeneralName.dNSName, dnsName)),
            )
        }
        val signer = JcaContentSignerBuilder("SHA256withRSA").build(issuerKeys.private)
        return JcaX509CertificateConverter().getCertificate(builder.build(signer))
    }
}
