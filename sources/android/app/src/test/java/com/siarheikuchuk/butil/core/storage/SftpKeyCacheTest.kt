package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import kotlin.io.path.createTempDirectory

class SftpKeyCacheTest {
    @Test
    fun createSftpTempKeyFile_UsesDistinctCacheNames() {
        val cacheDir = createTempDirectory(prefix = "butil-sftp-cache-").toFile()
        try {
            val first = createSftpTempKeyFile(cacheDir)
            val second = createSftpTempKeyFile(cacheDir)
            assertTrue(first.name.startsWith("sftp-"))
            assertTrue(first.name.endsWith(".key"))
            assertTrue(second.name.startsWith("sftp-"))
            assertTrue(second.name.endsWith(".key"))
            assertNotEquals(first.canonicalFile, second.canonicalFile)
            assertTrue(first.exists())
            assertTrue(second.exists())
        } finally {
            cacheDir.deleteRecursively()
        }
    }

    @Test
    fun deleteTemporaryFile_RemovesCopiedKeyAndLeavesOriginalPath() {
        val cacheDir = createTempDirectory(prefix = "butil-sftp-cache-").toFile()
        val original = File(cacheDir, "original.key").apply { writeText("original-key") }
        try {
            val copied = createSftpTempKeyFile(cacheDir).apply { writeText("copied-key") }
            MaterializedSftpKey(copied.absolutePath, copied).deleteTemporaryFile()
            MaterializedSftpKey(original.absolutePath, null).deleteTemporaryFile()

            assertFalse(copied.exists())
            assertTrue(original.exists())
        } finally {
            cacheDir.deleteRecursively()
        }
    }
}
