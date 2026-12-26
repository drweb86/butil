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
    fun bundledChinaRoots_HaveExpectedFingerprints() {
        val china = ExtraRootCertificates.forRegion("china")
        assertEquals(23, china.size)
        assertEquals(
            setOf(
                "8A71DE6559336F426C26E53880D00D88A18DA4C6A91F0DCB6194E206C5C96387",
                "30FBBA2C32238E2A98547AF97931E550428B9B3F1C8EEB6633DCFA86C5B27DD3",
                "F3896F88FE7C0A882766A7FA6AD2749FB57A7F3E98FB769C1FA7B09C2C44D5AE",
                "574DF6931E278039667B720AFDC1600FC27EB66DD3092979FB73856487212882",
                "E0D3226AEB1163C2E48FF9BE3B50B4C6431BE7BB1EACC5C36B5D5EC509039A08",
                "BE4B56CB5056C0136A526DF444508DAA36A0B54F42E4AC38F72AF470E479654C",
                "06C08D7DAFD876971EB1124FE67F847EC0C7A158D3EA53CBE940E2EA9791F4C3",
                "C0076B9EF0531FB1A656D67C4EBE97CD5DBAA41EF44598ACC2489878C92D8711",
                "FF112D2CFCF312D74616939F92DC6CE6E5125C4FC6AB8E7134C3B8DADABDBACD",
                "D03F82E2DCFB65F883D9B549BD57989656A127246C1582979CE6BCB1F9AA1181",
                "7DA12702A4B019EBB1EEDCB1F06D09D641722DE7C2018E481766543AD62E580D",
                "1EC27345101A4D5F8EB4BD0828C73A589BB68E069DEF02841ED943C1E68B4A18",
                "2A3CAC9C7DE4019C43546C73FB5B00B7FDA1B92ADC8D85BA43E6A34898EB00D6",
                "5FC09A7DB2B91E876CBEA87060A9FEDF0291698150977853BC4B5AA654989FBD",
                "AA486528A63D0017D2C7077B567FC2875B4BB266783CD8A58B726F9AC297201F",
                "307C77562B1532AE5FA6E63ED597CD54A0CBCC111F3598A7CCB2E19DD1351362",
                "6A19BCC7FAD2A5664F779BF143A72A2B079AC476E56FACBA48C352635CB4718F",
                "B57F25B3469D18984D8B77C1534AF005B884D7BFF6D56E95D538815966908004",
                "8ECEA3AEF6B76A2A96D22F558806224C7BDDA6C0F5163BBA91488DF0A1ECB4F8",
                "8C18BBBA690D957DE6A56AE919335F443431C1D58A8634B336EE239D381AC933",
                "837DA2D7BC4C963F760B5F9C3020A5A6DEA072D866BDB9F7AE68B2B89EF37DF2",
                "6A92AA802C87B9852F6BA11A3F912B4B02465E202AA388FEAD7E517DC7CA0227",
                "305AE8BFDE2FA59DBA25243E10C82237AA50516099F32579308E32C02CE10536",
            ),
            china.map(::sha256).toSet(),
        )
    }

    @Test
    fun combinedTrustManager_IncludesBundledRussiaAndChinaRoots() {
        val trust = TlsTrust.trustManager()
            ?: throw AssertionError("Combined trust manager was not created.")
        val accepted = trust.acceptedIssuers.map(::sha256).toSet()
        (ExtraRootCertificates.forRegion("russia") + ExtraRootCertificates.forRegion("china"))
            .filter { certificate ->
                val name = certificate.publicKey.algorithm
                val ordinaryTls = name.equals("RSA", ignoreCase = true) || name.equals("EC", ignoreCase = true)
                ordinaryTls && !certificate.sigAlgOID.startsWith("1.2.156.10197.")
            }
            .forEach { certificate ->
                assertTrue(accepted.contains(sha256(certificate)))
            }
    }

    @Test
    fun sslSocketFactory_UsesCombinedTrustManager() {
        val factory = TlsTrust.sslSocketFactory()
        assertTrue(factory.defaultCipherSuites.isNotEmpty())
        val trust = TlsTrust.trustManager()
            ?: throw AssertionError("Combined trust manager was not created.")
        val accepted = trust.acceptedIssuers.map(::sha256).toSet()
        ExtraRootCertificates.forRegion("russia")
            .filter { certificate ->
                val name = certificate.publicKey.algorithm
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
