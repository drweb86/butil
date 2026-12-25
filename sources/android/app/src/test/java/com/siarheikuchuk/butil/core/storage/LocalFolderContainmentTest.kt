package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files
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

    @Test
    fun listFileEntries_SkipsSymbolicLinkOutsideRoot() {
        val root = createTempDirectory(prefix = "butil-root-").toFile()
        val outside = createTempDirectory(prefix = "butil-outside-").toFile()
        try {
            File(root, "inside.txt").writeText("inside")
            File(outside, "secret.txt").writeText("SECRET-OUTSIDE")
            val link = File(root, "to-outside")
            val created = try {
                Files.createSymbolicLink(link.toPath(), outside.toPath())
                true
            } catch (_: Exception) {
                false
            }
            assumeTrue("Symbolic links are not available.", created)

            val names = LocalFolder.listFileEntries(root).map { it.relativePath }
            assertEquals(listOf("inside.txt"), names)
            assertTrue(File(outside, "secret.txt").exists())
        } finally {
            File(root, "to-outside").delete()
            root.deleteRecursively()
            outside.deleteRecursively()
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
