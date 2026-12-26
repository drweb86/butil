package com.siarheikuchuk.butil.core.tasks

import com.siarheikuchuk.butil.core.services.EncryptionService
import com.siarheikuchuk.butil.core.storage.Storage
import java.io.File
import java.time.LocalDate
import java.time.ZoneOffset
import kotlin.math.ceil
import kotlin.math.min

object StorageEncryptionMigration {
    private val partialMigrationUntil = LocalDate.of(2027, 6, 30)
    private val phaseOut = LocalDate.of(2027, 12, 25)

    fun migrate(
        storage: Storage,
        state: BackupState,
        password: String,
        directory: File,
        powershellFileName: String,
        shellFileName: String,
        onProgress: (String) -> Unit,
        alreadyLatestFormat: String,
        migratingFormat: String,
        today: LocalDate = LocalDate.now(ZoneOffset.UTC),
    ): Boolean {
        val allFiles = collectStorageFiles(state)
        val pending = allFiles.filter { isAES256V1(it.key) }
        if (pending.isEmpty()) {
            onProgress(alreadyLatestFormat)
            return false
        }
        val limit = migrationLimit(allFiles.size, pending.size, today)
        if (limit == 0) return false

        val selected = pending.entries.take(limit)
        val migrated = mutableListOf<String>()
        selected.forEach { entry ->
            onProgress(String.format(migratingFormat, entry.key))
            val result = migrateFile(storage, entry.value, directory)
            applyMigratedName(state, entry.key, result)
            migrated += entry.key
        }

        val stateFile = BackupStateCodec.write(storage, password, state, directory)
        IntegrityVerificationScript.write(storage, state, stateFile, directory, powershellFileName, shellFileName)
        migrated.forEach { oldName ->
            storage.delete(oldName)
        }
        return true
    }

    internal fun migrationLimit(allFileCount: Int, unmigratedCount: Int, today: LocalDate): Int {
        if (unmigratedCount <= 0 || allFileCount <= 0) return 0
        if (today.isBefore(partialMigrationUntil)) {
            return min(unmigratedCount, ceil(allFileCount * 0.10).toInt())
        }
        if (!today.isAfter(phaseOut)) return unmigratedCount
        return 0
    }

    private fun collectStorageFiles(state: BackupState): Map<String, BackupStorageFile> {
        val files = linkedMapOf<String, BackupStorageFile>()
        state.versions.forEach { version ->
            version.changes.forEach { change ->
                (change.createdFiles + change.updatedFiles).forEach { file ->
                    val name = file.storageRelativeFileName
                    if (!files.containsKey(name)) files[name] = file
                }
            }
        }
        return files
    }

    private fun isAES256V1(relativeName: String): Boolean {
        return relativeName.endsWith(".aes256v1", ignoreCase = true)
    }

    private fun migrateFile(storage: Storage, storageFile: BackupStorageFile, directory: File): MigratedFile {
        val oldName = storageFile.storageRelativeFileName
        val newName = oldName.dropLast(BackupStateCodec.AES_EXTENSION.length) + BackupStateCodec.AES_EXTENSION_V2
        val downloaded = File(directory, "migrate.aes256v1")
        val plain = File(directory, "migrate.plain")
        val encrypted = File(directory, "migrate.aes256v2")
        storage.download(oldName).use { input -> downloaded.outputStream().use { output -> input.copyTo(output) } }

        EncryptionService().decryptAes256File(downloaded.absolutePath, plain.absolutePath, storageFile.storagePassword)

        EncryptionService().encryptAes256File(plain.absolutePath, encrypted.absolutePath, storageFile.storagePassword)
        storage.upload(newName, encrypted.length()) { encrypted.inputStream() }
        downloaded.delete()
        plain.delete()
        val result = MigratedFile(newName, encrypted.length(), FileHash.sha512(encrypted))
        encrypted.delete()
        return result
    }

    private fun applyMigratedName(state: BackupState, oldName: String, migrated: MigratedFile) {
        state.versions.forEach { version ->
            version.changes.forEach { change ->
                (change.createdFiles + change.updatedFiles).forEach { file ->
                    if (file.storageRelativeFileName == oldName) {
                        file.storageRelativeFileName = migrated.name
                        file.storageFileNameSize = migrated.size
                        file.storageIntegrityMethod = BackupNames.SHA512
                        file.storageIntegrityMethodInfo = migrated.hash
                        file.storageMethod = BackupNames.AES
                    }
                }
            }
        }
    }

    private data class MigratedFile(val name: String, val size: Long, val hash: String)
}
