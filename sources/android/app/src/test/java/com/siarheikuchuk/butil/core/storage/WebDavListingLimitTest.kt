package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.ByteArrayInputStream

class WebDavListingLimitTest {
    @Test
    fun readAsciiLine_AcceptsLineWithinLimit() {
        val input = ByteArrayInputStream("HTTP/1.1 207 Multi-Status\r\n".toByteArray())
        assertEquals("HTTP/1.1 207 Multi-Status", readAsciiLine(input, 64))
    }

    @Test
    fun readAsciiLine_RejectsLineOverLimit() {
        val input = ByteArrayInputStream(("A".repeat(9) + "\r\n").toByteArray())
        val error = assertThrows(IllegalStateException::class.java) {
            readAsciiLine(input, 8)
        }
        assertEquals("WebDAV reply line exceeded 8 bytes.", error.message)
    }

    @Test
    fun readBytesCapped_AcceptsBodyWithinLimit() {
        val body = "ok".toByteArray()
        assertArrayEquals(body, ByteArrayInputStream(body).readBytesCapped(8))
    }

    @Test
    fun readBytesCapped_RejectsBodyOverLimit() {
        val error = assertThrows(IllegalStateException::class.java) {
            ByteArrayInputStream(ByteArray(9)).readBytesCapped(8)
        }
        assertEquals("WebDAV listing exceeded 8 bytes.", error.message)
    }
}
