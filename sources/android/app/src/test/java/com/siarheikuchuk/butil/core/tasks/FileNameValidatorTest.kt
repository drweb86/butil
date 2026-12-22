package com.siarheikuchuk.butil.core.tasks

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class FileNameValidatorTest {
    @Test
    fun isValid_AcceptsFileNames() {
        assertTrue(FileNameValidator.isValid("Photos"))
        assertTrue(FileNameValidator.isValid("My Backup"))
        assertTrue(FileNameValidator.isValid("task (1)"))
    }

    @Test
    fun isValid_RejectsUnsafeNames() {
        assertFalse(FileNameValidator.isValid(""))
        assertFalse(FileNameValidator.isValid("   "))
        assertFalse(FileNameValidator.isValid(".."))
        assertFalse(FileNameValidator.isValid("a..b"))
        assertFalse(FileNameValidator.isValid("a/b"))
        assertFalse(FileNameValidator.isValid("a\\b"))
        assertFalse(FileNameValidator.isValid("a:b"))
        assertFalse(FileNameValidator.isValid("a*b"))
    }
}
