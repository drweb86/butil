package com.siarheikuchuk.butil.core.storage

import org.bouncycastle.asn1.x500.X500Name
import org.bouncycastle.asn1.x509.Extension
import org.bouncycastle.asn1.x509.GeneralName
import org.bouncycastle.asn1.x509.GeneralNames
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter
import org.bouncycastle.cert.jcajce.JcaX509v3CertificateBuilder
import org.bouncycastle.operator.jcajce.JcaContentSignerBuilder
import com.siarheikuchuk.butil.core.tls.TlsCertificatePin
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigInteger
import java.net.InetAddress
import java.net.Socket
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.Date
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLHandshakeException
import javax.net.ssl.SSLServerSocket
import javax.net.ssl.SSLSocketFactory
import javax.net.ssl.X509TrustManager

class WebDavTlsTest {
    @Test
    fun handshake_AcceptsCertificateForConfiguredHost() {
        withTlsServer("webdav.example.com") { port, factory, _ ->
            Socket().use { raw ->
                raw.connect(java.net.InetSocketAddress(InetAddress.getByName("127.0.0.1"), port), 5_000)
                startWebDavTls(raw, "webdav.example.com", port, factory).use { ssl ->
                    assertTrue(ssl.isConnected)
                }
            }
        }
    }

    @Test
    fun handshake_AcceptsPinnedCertificateForDifferentHost() {
        withTlsServer("other.example.com") { port, factory, certificate ->
            Socket().use { raw ->
                raw.connect(java.net.InetSocketAddress(InetAddress.getByName("127.0.0.1"), port), 5_000)
                val pinHex = certificate.encoded.joinToString("") { "%02X".format(it) }
                val pin = TlsCertificatePin({ pinHex }, { }, autodetect = false)
                startWebDavTls(raw, "webdav.example.com", port, factory, pin).use { ssl ->
                    assertTrue(ssl.isConnected)
                }
            }
        }
    }

    @Test
    fun handshake_RejectsCertificateForDifferentHost() {
        withTlsServer("other.example.com") { port, factory, _ ->
            Socket().use { raw ->
                raw.connect(java.net.InetSocketAddress(InetAddress.getByName("127.0.0.1"), port), 5_000)
                assertThrows(SSLHandshakeException::class.java) {
                    startWebDavTls(raw, "webdav.example.com", port, factory)
                }
            }
        }
    }

    private fun withTlsServer(dnsName: String, block: (Int, SSLSocketFactory, X509Certificate) -> Unit) {
        val issued = certificate(dnsName)
        val serverContext = sslContext(issued, trust = null)
        val clientContext = sslContext(issued, trust = issued.certificate)
        val server = serverContext.serverSocketFactory.createServerSocket(0, 1, InetAddress.getByName("127.0.0.1")) as SSLServerSocket
        val thread = Thread {
            try {
                server.accept().use { socket ->
                    socket.inputStream.read()
                }
            } catch (_: Exception) {
            }
        }
        thread.start()
        try {
            block(server.localPort, clientContext.socketFactory, issued.certificate)
        } finally {
            server.close()
            thread.join(5_000)
        }
    }

    private fun sslContext(issued: IssuedCertificate, trust: X509Certificate?): SSLContext {
        val keys = KeyStore.getInstance("PKCS12").apply {
            load(null)
            setKeyEntry("server", issued.keyPair.private, CharArray(0), arrayOf(issued.certificate))
        }
        val keyManagers = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply {
            init(keys, CharArray(0))
        }.keyManagers
        val trustManagers = if (trust == null) null else arrayOf(WebDavAcceptingTrustManager(trust))
        return SSLContext.getInstance("TLS").apply {
            init(keyManagers, trustManagers, null)
        }
    }

    private fun certificate(dnsName: String): IssuedCertificate {
        val keyPair = KeyPairGenerator.getInstance("RSA").apply { initialize(2048) }.generateKeyPair()
        val now = Date()
        val until = Date(now.time + 86_400_000L)
        val name = X500Name("CN=$dnsName")
        val builder = JcaX509v3CertificateBuilder(name, BigInteger.ONE, now, until, name, keyPair.public)
        builder.addExtension(Extension.subjectAlternativeName, false, GeneralNames(GeneralName(GeneralName.dNSName, dnsName)))
        val signer = JcaContentSignerBuilder("SHA256withRSA").build(keyPair.private)
        val certificate = JcaX509CertificateConverter().getCertificate(builder.build(signer))
        return IssuedCertificate(keyPair, certificate)
    }

    private data class IssuedCertificate(val keyPair: KeyPair, val certificate: X509Certificate)
}

private class WebDavAcceptingTrustManager(
    private val trusted: X509Certificate,
) : X509TrustManager {
    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        val presented = chain?.firstOrNull() ?: throw CertificateException("missing")
        if (!presented.encoded.contentEquals(trusted.encoded)) throw CertificateException("untrusted")
    }

    override fun getAcceptedIssuers(): Array<X509Certificate> = arrayOf(trusted)
}
