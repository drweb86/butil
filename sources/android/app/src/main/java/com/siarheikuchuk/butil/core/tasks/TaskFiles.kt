package com.siarheikuchuk.butil.core.tasks

import java.io.File

internal object TaskFiles {
    fun contained(directory: File, taskName: String, suffix: String): File {
        if (!FileNameValidator.isValid(taskName)) {
            throw IllegalArgumentException("Invalid task name.")
        }
        val root = directory.canonicalFile
        val target = File(root, taskName + suffix).canonicalFile
        val prefix = if (root.path.endsWith(File.separator)) root.path else root.path + File.separator
        if (!target.path.startsWith(prefix)) {
            throw IllegalArgumentException("Task path escapes the storage directory.")
        }
        return target
    }
}
