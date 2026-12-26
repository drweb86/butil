package com.siarheikuchuk.butil.core.services

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.nio.charset.StandardCharsets
import java.nio.file.Files

class EncryptionServiceTest {
    @Test
    fun encryptDecrypt_RoundTrip_Works() {
        val service = EncryptionService()
        val plain = "hello-security".toByteArray(StandardCharsets.UTF_8)
        val encrypted = service.encryptAes256(plain, "strong-password")
        val decrypted = service.decryptAes256(encrypted, "strong-password")
        assertArrayEquals(plain, decrypted)
        assertEquals(2, encrypted[0].toInt() and 0xFF)
    }

    @Test
    fun decrypt_LegacyV1Payload_IsSupported() {
        val plain = "legacy-content".toByteArray(StandardCharsets.UTF_8)
        val encryptedOutput = ByteArrayOutputStream()
        EncryptionServiceV1.encrypt(ByteArrayInputStream(plain), encryptedOutput, "legacy-password")
        val decrypted = EncryptionService().decryptAes256(encryptedOutput.toByteArray(), "legacy-password")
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

    @Test
    fun decryptFile_WrongPassword_DoesNotLeaveOutputOrOverwriteDestination() {
        val service = EncryptionService()
        val dir = Files.createTempDirectory("butil-enc-").toFile()
        try {
            val plain = File(dir, "plain.txt")
            val encrypted = File(dir, "plain.txt.aes256")
            val missingOutput = File(dir, "missing-out.txt")
            val existingOutput = File(dir, "existing-out.txt")
            plain.writeBytes(("A".repeat(200) + "SECRET-PLAINTEXT-MARKER").toByteArray(StandardCharsets.UTF_8))
            service.encryptAes256File(plain.absolutePath, encrypted.absolutePath, "correct-password")
            existingOutput.writeText("PREVIOUS-DESTINATION-CONTENT")

            val missing = assertThrows(InvalidPasswordException::class.java) {
                service.decryptAes256File(encrypted.absolutePath, missingOutput.absolutePath, "wrong-password")
            }
            val existing = assertThrows(InvalidPasswordException::class.java) {
                service.decryptAes256File(encrypted.absolutePath, existingOutput.absolutePath, "wrong-password")
            }

            assertEquals("The password is incorrect.", missing.message)
            assertEquals(missing.message, existing.message)
            assertFalse(missingOutput.exists())
            assertEquals("PREVIOUS-DESTINATION-CONTENT", existingOutput.readText())
            assertTrue(dir.listFiles()?.none { it.name.startsWith("butil-decrypt-") } ?: true)
        } finally {
            dir.deleteRecursively()
        }
    }

    @Test
    fun decryptFile_TamperedCiphertext_DoesNotLeavePartialPlaintext() {
        val service = EncryptionService()
        val dir = Files.createTempDirectory("butil-enc-").toFile()
        try {
            val plain = File(dir, "plain.txt")
            val encrypted = File(dir, "plain.txt.aes256")
            val output = File(dir, "out.txt")
            plain.writeBytes(("A".repeat(200) + "SECRET-PLAINTEXT-MARKER").toByteArray(StandardCharsets.UTF_8))
            service.encryptAes256File(plain.absolutePath, encrypted.absolutePath, "correct-password")
            val tampered = encrypted.readBytes()
            tampered[tampered.lastIndex] = (tampered[tampered.lastIndex].toInt() xor 0x01).toByte()
            encrypted.writeBytes(tampered)

            val error = assertThrows(InvalidPasswordException::class.java) {
                service.decryptAes256File(encrypted.absolutePath, output.absolutePath, "correct-password")
            }

            assertEquals("The password is incorrect.", error.message)
            assertFalse(output.exists())
            assertTrue(dir.listFiles()?.none { it.name.startsWith("butil-decrypt-") } ?: true)
        } finally {
            dir.deleteRecursively()
        }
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
