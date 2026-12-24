package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import kotlin.io.path.createTempDirectory

class LocalFolderContainmentTest {
    @Test
    fun resolveInside_KeepsFilesUnderRoot() {
        val root = createTempDirectory(prefix = "butil-root-").toFile()
        try {
            val resolved = LocalFolder.resolveInside(root.absolutePath, "docs/readme.txt")
            assertEquals(File(root, "docs/readme.txt").canonicalFile, resolved)
            assertTrue(resolved.path.startsWith(root.canonicalFile.path))
        } finally {
            root.deleteRecursively()
        }
    }

    @Test
    fun resolveInside_RejectsParentAndAbsolutePaths() {
        val root = createTempDirectory(prefix = "butil-root-").toFile()
        val outside = File(root.parentFile, "butil-outside-${System.nanoTime()}.txt")
        try {
            assertRejected { LocalFolder.resolveInside(root.absolutePath, "../${outside.name}") }
            assertRejected { LocalFolder.resolveInside(root.absolutePath, outside.absolutePath) }
            assertFalse(outside.exists())
        } finally {
            outside.delete()
            root.deleteRecursively()
        }
    }

    private fun assertRejected(action: () -> Unit) {
        try {
            action()
            throw AssertionError("Exception expected.")
        } catch (_: IllegalArgumentException) {
        }
    }
}
