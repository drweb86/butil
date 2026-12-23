package com.siarheikuchuk.butil.core.services

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.nio.charset.StandardCharsets

class EncryptionServiceTest {
    @Test
    fun encryptDecrypt_RoundTrip_Works() {
        val service = EncryptionService()
        val plain = "hello-security".toByteArray(StandardCharsets.UTF_8)
        val encrypted = service.encryptAes256(plain, "strong-password")
        val decrypted = service.decryptAes256(encrypted, "strong-password")
        assertArrayEquals(plain, decrypted)
    }

    @Test(timeout = 5000)
    fun decryptV1_TooLargeIterations_Throws() {
        decryptAndExpectFailure(createV1Header(iterations = 1_000_000_000))
    }

    @Test(timeout = 5000)
    fun decryptV1_ZeroIterations_Throws() {
        decryptAndExpectFailure(createV1Header(iterations = 0))
    }

    @Test(timeout = 5000)
    fun decryptV1_UnsupportedKeySize_Throws() {
        decryptAndExpectFailure(createV1Header(keySizeBits = 0x7FFFFFF0))
    }

    @Test(timeout = 5000)
    fun decryptV1_UnsupportedBlockSize_Throws() {
        decryptAndExpectFailure(createV1Header(blockSizeBits = 192))
    }

    @Test(timeout = 5000)
    fun decryptV1_OversizedHashAlgorithmName_Throws() {
        val output = ByteArrayOutputStream()
        writeInt32Le(output, 1)
        writeInt32Le(output, 256)
        writeInt32Le(output, 128)
        writeInt32Le(output, 1000)
        write7BitEncodedInt(output, Int.MAX_VALUE)
        decryptAndExpectFailure(output.toByteArray())
    }

    @Test(timeout = 5000)
    fun decryptV1_UnknownHashAlgorithm_Throws() {
        decryptAndExpectFailure(createV1Header(hashAlgorithm = "SHA256"))
    }

    private fun decryptAndExpectFailure(payload: ByteArray) {
        val service = EncryptionService()
        assertThrows(Exception::class.java) {
            service.decryptAes256(ByteArrayInputStream(payload), ByteArrayOutputStream(), "pw")
        }
    }

    private fun createV1Header(
        version: Int = 1,
        keySizeBits: Int = 256,
        blockSizeBits: Int = 128,
        iterations: Int = 1000,
        hashAlgorithm: String = "SHA512",
    ): ByteArray {
        val output = ByteArrayOutputStream()
        writeInt32Le(output, version)
        writeInt32Le(output, keySizeBits)
        writeInt32Le(output, blockSizeBits)
        writeInt32Le(output, iterations)
        val hashBytes = hashAlgorithm.toByteArray(StandardCharsets.US_ASCII)
        write7BitEncodedInt(output, hashBytes.size)
        output.write(hashBytes)
        output.write(ByteArray(32))
        output.write(ByteArray(16))
        return output.toByteArray()
    }

    private fun writeInt32Le(output: ByteArrayOutputStream, value: Int) {
        output.write(value and 0xFF)
        output.write(value ushr 8 and 0xFF)
        output.write(value ushr 16 and 0xFF)
        output.write(value ushr 24 and 0xFF)
    }

    private fun write7BitEncodedInt(output: ByteArrayOutputStream, value: Int) {
        var remaining = value
        while (remaining > 0x7F) {
            output.write((remaining and 0x7F) or 0x80)
            remaining = remaining ushr 7
        }
        output.write(remaining)
    }
}
