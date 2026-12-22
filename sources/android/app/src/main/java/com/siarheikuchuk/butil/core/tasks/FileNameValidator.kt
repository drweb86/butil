package com.siarheikuchuk.butil.core.tasks

object FileNameValidator {
    private val invalidFileNameChars = charArrayOf('"', '<', '>', '|', ':', '*', '?', '\\', '/')

    fun isValid(name: String): Boolean {
        if (name.isBlank()) return false
        if (name.contains("..") || name.contains('/') || name.contains('\\')) return false
        if (name.any { it.isISOControl() }) return false
        if (name.any { it in invalidFileNameChars }) return false
        return true
    }
}
