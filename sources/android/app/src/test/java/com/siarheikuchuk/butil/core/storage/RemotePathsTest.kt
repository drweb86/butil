package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class RemotePathsTest {
    @Test
    fun normalizeRelative_RejectsParentSegments() {
        assertFalse(RemotePaths.isValidRelative("backups/../other"))
        assertFalse(RemotePaths.isValidRelative(".."))
        assertFalse(RemotePaths.isValidRelative("/data/data/other/secret"))
        assertFalse(RemotePaths.isValidRelative("C:/Users/victim/secret.txt"))
        assertTrue(RemotePaths.isValidRelative("backups/my-pc"))
        assertTrue(RemotePaths.isValidRelative("", allowEmpty = true))
        assertEquals("backups/my-pc", RemotePaths.normalizeRelative("backups/./my-pc"))
        assertFalse(RemotePaths.isValidRelative("folder/\nfile.txt"))
        assertFalse(RemotePaths.isValidRelative("folder/\r\nfile.txt"))
    }
}
