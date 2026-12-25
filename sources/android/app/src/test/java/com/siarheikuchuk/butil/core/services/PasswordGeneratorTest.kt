package com.siarheikuchuk.butil.core.services

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class PasswordGeneratorTest {
    @Test
    fun generate_UsesDesktopLengthAndAlphabet() {
        val password = PasswordGenerator.generate()
        assertEquals(PasswordGenerator.LENGTH, password.length)
        assertTrue(password.all { it.isLetterOrDigit() && it.code < 128 })
        assertNotEquals(password, PasswordGenerator.generate())
    }
}
