package com.siarheikuchuk.butil.core.tasks

import org.junit.Assert.assertEquals
import org.junit.Test

class BackupNamesTest {
    @Test
    fun relativeTo_ReturnsPathUnderFolder() {
        assertEquals("notes/a.txt", BackupNames.relativeTo("C:\\backup\\docs", "C:\\backup\\docs\\notes\\a.txt"))
        assertEquals("file.txt", BackupNames.relativeTo("x:\\", "x:\\file.txt"))
    }

    @Test
    fun relativeTo_RejectsTraversalAndForeignRoots() {
        assertRejected { BackupNames.relativeTo("x:\\", "x:\\..\\..\\evil.txt") }
        assertRejected { BackupNames.relativeTo("X", "X\\C:\\Users\\victim\\payload.exe") }
        assertRejected { BackupNames.relativeTo("C:\\backup\\docs", "C:\\Windows\\evil.txt") }
    }

    private fun assertRejected(action: () -> Unit) {
        try {
            action()
            throw AssertionError("Exception expected.")
        } catch (_: IllegalArgumentException) {
        }
    }
}
