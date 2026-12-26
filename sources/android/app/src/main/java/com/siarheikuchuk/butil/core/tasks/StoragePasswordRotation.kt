package com.siarheikuchuk.butil.core.tasks

import com.siarheikuchuk.butil.core.storage.Storage
import java.io.File

object StoragePasswordRotation {
    fun stateExists(storage: Storage): Boolean = BackupStateCodec.stateExists(storage)

    fun storageAlreadyUsesPassword(storage: Storage, password: String, directory: File): Boolean {
        return try {
            if (!stateExists(storage)) return false
            BackupStateCodec.read(storage, password, directory)
            true
        } catch (_: Exception) {
            false
        }
    }

    fun change(
        storage: Storage,
        oldPassword: String,
        newPassword: String,
        directory: File,
        powershellFileName: String,
        shellFileName: String,
    ): String? {
        if (oldPassword == newPassword) return null
        return try {
            if (!stateExists(storage)) return null
            if (storageAlreadyUsesPassword(storage, newPassword, directory)) return null
            val state = BackupStateCodec.read(storage, oldPassword, directory)
            val stateFile = BackupStateCodec.write(storage, newPassword, state, directory)
            IntegrityVerificationScript.write(storage, state, stateFile, directory, powershellFileName, shellFileName)
            null
        } catch (error: Exception) {
            error.message ?: error.toString()
        }
    }
}
