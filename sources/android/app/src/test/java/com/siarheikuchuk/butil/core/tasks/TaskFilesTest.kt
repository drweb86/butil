package com.siarheikuchuk.butil.core.tasks

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import kotlin.io.path.createTempDirectory

class TaskFilesTest {
    @Test
    fun contained_KeepsValidNamesUnderRoot() {
        val root = createTempDirectory(prefix = "butil-tasks-").toFile()
        try {
            val resolved = TaskFiles.contained(root, "Photos", ".v3.json")
            assertEquals(File(root, "Photos.v3.json").canonicalFile, resolved)
            assertTrue(resolved.path.startsWith(root.canonicalFile.path))
        } finally {
            root.deleteRecursively()
        }
    }

    @Test
    fun contained_RejectsTraversalAndAbsoluteNames() {
        val root = createTempDirectory(prefix = "butil-tasks-").toFile()
        try {
            assertRejected { TaskFiles.contained(root, "../secret", ".v3.json") }
            assertRejected { TaskFiles.contained(root, "..\\secret", ".status.txt") }
            assertRejected { TaskFiles.contained(root, "/tmp/abs", ".started.txt") }
            assertRejected { TaskFiles.contained(root, "a/b", ".txt") }
            assertRejected { TaskFiles.contained(root, "", ".txt") }
        } finally {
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
