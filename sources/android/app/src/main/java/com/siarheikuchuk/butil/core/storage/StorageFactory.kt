package com.siarheikuchuk.butil.core.storage

import android.content.Context
import android.net.Uri
import com.siarheikuchuk.butil.R
import java.io.File
import java.io.InputStream

object StorageFactory {
    fun open(context: Context, settings: StorageSettings, autodetect: Boolean): Storage {
        return when (settings) {
            is FolderSettings -> LocalFolder.storage(context, settings)
            is FtpsSettings -> FtpsStorage(context, settings, autodetect)
            is SftpSettings -> openSftp(context, settings, autodetect)
            is WebDavSettings -> WebDavStorage(context, settings, autodetect)
            is S3Settings -> S3Storage(settings, autodetect)
            is AzureBlobSettings -> AzureBlobStorage(settings, autodetect)
            is SambaSettings -> SambaStorage(context, settings)
            is NfsSettings -> NfsStorage(settings)
        }
    }

    fun test(context: Context, settings: StorageSettings): String? {
        if (settings.quotaGb < 0) return context.getString(R.string.error_quota)
        return try {
            open(context, settings, autodetect = true).use { storage ->
                val readError = storage.test()
                if (!readError.isNullOrBlank()) return readError
                writeProbe(storage)
                null
            }
        } catch (error: Exception) {
            error.message ?: error.toString()
        }
    }

    private fun writeProbe(storage: Storage) {
        val folder = "BUtil check " + java.util.UUID.randomUUID()
        val file = "$folder/" + java.util.UUID.randomUUID()
        val payload = "butil".toByteArray(Charsets.UTF_8)
        storage.upload(file, payload.size.toLong()) { payload.inputStream() }
        storage.deleteFolder(folder)
    }

    private fun openSftp(context: Context, settings: SftpSettings, autodetect: Boolean): Storage {
        val key = materializeKey(context, settings.keyFile)
        try {
            // SSHJ reads the key file during authentication in the SftpStorage constructor.
            return SftpStorage(context, settings, autodetect, key.path)
        } finally {
            key.deleteTemporaryFile()
        }
    }

    private fun materializeKey(context: Context, location: String?): MaterializedSftpKey {
        if (location.isNullOrBlank()) return MaterializedSftpKey(null, null)
        if (!location.startsWith("content:")) return MaterializedSftpKey(location, null)
        val uri = Uri.parse(location)
        val target = createSftpTempKeyFile(context.cacheDir)
        try {
            context.contentResolver.openInputStream(uri)?.use { input ->
                target.outputStream().use { output -> StorageIo.copy(input, output) }
            } ?: throw IllegalArgumentException("Key file cannot be read.")
            return MaterializedSftpKey(target.absolutePath, target)
        } catch (error: Exception) {
            deleteSftpTempKeyFile(target)
            throw error
        }
    }
}

internal data class MaterializedSftpKey(val path: String?, val temporaryFile: File?) {
    fun deleteTemporaryFile() {
        deleteSftpTempKeyFile(temporaryFile)
    }
}

internal fun createSftpTempKeyFile(cacheDir: File): File =
    File.createTempFile("sftp-", ".key", cacheDir)

internal fun deleteSftpTempKeyFile(file: File?) {
    if (file != null && file.exists() && !file.delete()) {
        file.deleteOnExit()
    }
}

internal fun InputStream.copyToFile(file: File) {
    file.outputStream().use { output -> StorageIo.copy(this, output) }
}
