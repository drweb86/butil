package com.siarheikuchuk.butil.core.tasks

import com.siarheikuchuk.butil.core.services.CompressionService
import com.siarheikuchuk.butil.core.services.EncryptionServiceV1
import com.siarheikuchuk.butil.core.storage.RemoteFile
import com.siarheikuchuk.butil.core.storage.Storage
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.io.InputStream
import java.nio.file.Files

class V1StateRestoreTest {
    @Test
    fun readAndRestore_V1StateAndV1Files_Works() {
        val root = Files.createTempDirectory("butil-android-v1-").toFile()
        try {
            val storageDir = File(root, "storage").apply { mkdirs() }
            val work = File(root, "work").apply { mkdirs() }
            val password = "android-v1-password"
            val plain = File(root, "notes.txt").apply { writeText("legacy-notes") }
            val relative = "2026-01-01-T-00-00-00/notes.aes256v1"
            val encrypted = File(storageDir, relative).apply { parentFile?.mkdirs() }
            val filePassword = "file-password"
            EncryptionServiceV1.encryptFile(plain.absolutePath, encrypted.absolutePath, filePassword)

            val fileState = BackupFileState(
                fileName = "C:\\source\\notes.txt",
                lastWriteUtcMillis = 1_767_225_600_000,
                size = plain.length(),
                sha512 = FileHash.sha512(plain),
            )
            val stored = BackupStorageFile(
                file = fileState,
                storageRelativeFileName = relative,
                storageFileNameSize = encrypted.length(),
                storageMethod = BackupNames.AES,
                storageIntegrityMethod = BackupNames.SHA512,
                storageIntegrityMethodInfo = FileHash.sha512(encrypted),
                storagePassword = filePassword,
            )
            val source = BackupSourceItem("source", "C:\\source", true)
            writeV1State(storageDir, password, stored, fileState, work)

            val storage = FolderTestStorage(storageDir)
            assertTrue(storage.exists(BackupNames.STATE_FILE))
            assertFalse(storage.exists(BackupNames.STATE_FILE_V2))

            val opened = BackupStateCodec.read(storage, password, work)
            assertEquals(1, opened.versions.size)
            val restoredFiles = BackupStateCodec.filesAt(opened, source, opened.versions.single())
            assertEquals(1, restoredFiles.size)
            val restored = extract(storage, restoredFiles.single(), password, work, "restored")
            assertArrayEquals(plain.readBytes(), restored.readBytes())
            assertTrue(storage.exists(BackupNames.STATE_FILE_V2))
        } finally {
            root.deleteRecursively()
        }
    }

    private fun writeV1State(
        storageDir: File,
        password: String,
        stored: BackupStorageFile,
        fileState: BackupFileState,
        work: File,
    ) {
        val json = File(work, "legacy-state.json")
        val brotli = File(work, "legacy-state.brotli")
        val encrypted = File(storageDir, BackupNames.STATE_FILE)
        json.writeText(
            """
            {
              "VersionStates": [
                {
                  "BackupDateUtc": "${BackupClock.format(1_767_225_600_000)}",
                  "SourceItemChanges": [
                    {
                      "SourceItem": { "Id": "source", "Target": "C:\\source", "IsFolder": true },
                      "DeletedFiles": [],
                      "UpdatedFiles": [],
                      "CreatedFiles": [
                        {
                          "FileState": {
                            "FileName": "${fileState.fileName.replace("\\", "\\\\")}",
                            "LastWriteTimeUtc": "${BackupClock.format(fileState.lastWriteUtcMillis)}",
                            "Size": ${fileState.size},
                            "Sha512": "${fileState.sha512}"
                          },
                          "StorageRelativeFileName": "${stored.storageRelativeFileName}",
                          "StorageFileNameSize": ${stored.storageFileNameSize},
                          "StorageMethod": "${stored.storageMethod}",
                          "StorageIntegrityMethod": "${stored.storageIntegrityMethod}",
                          "StorageIntegrityMethodInfo": "${stored.storageIntegrityMethodInfo}",
                          "StoragePassword": "${stored.storagePassword}"
                        }
                      ]
                    }
                  ]
                }
              ],
              "LastSourceItemStates": [
                {
                  "SourceItem": { "Id": "source", "Target": "C:\\source", "IsFolder": true },
                  "FileStates": [
                    {
                      "FileName": "${fileState.fileName.replace("\\", "\\\\")}",
                      "LastWriteTimeUtc": "${BackupClock.format(fileState.lastWriteUtcMillis)}",
                      "Size": ${fileState.size},
                      "Sha512": "${fileState.sha512}"
                    }
                  ]
                }
              ]
            }
            """.trimIndent(),
        )
        CompressionService().compressBrotliFile(json.absolutePath, brotli.absolutePath)
        EncryptionServiceV1.encryptFile(brotli.absolutePath, encrypted.absolutePath, password)
    }

    private class FolderTestStorage(private val root: File) : Storage {
        override fun upload(relativeFileName: String, length: Long, open: () -> InputStream) {
            val target = resolve(relativeFileName)
            target.parentFile?.mkdirs()
            open().use { input -> target.outputStream().use { output -> input.copyTo(output) } }
        }

        override fun exists(relativeFileName: String): Boolean = resolve(relativeFileName).isFile

        override fun deleteFolder(relativeFolderName: String) {
            resolve(relativeFolderName).deleteRecursively()
        }

        override fun test(): String? = if (root.isDirectory) null else "missing"

        override fun download(relativeFileName: String): InputStream = resolve(relativeFileName).inputStream()

        override fun delete(relativeFileName: String) {
            resolve(relativeFileName).delete()
        }

        override fun listFiles(): List<RemoteFile> {
            return root.walkTopDown()
                .filter { it.isFile }
                .map {
                    RemoteFile(
                        relativePath = it.relativeTo(root).invariantSeparatorsPath,
                        length = it.length(),
                        modifiedUtcMillis = it.lastModified(),
                    )
                }
                .toList()
        }

        override fun listFolders(): List<String> {
            return root.listFiles()?.filter { it.isDirectory }?.map { it.name }.orEmpty()
        }

        private fun resolve(relative: String): File = File(root, relative.replace('/', File.separatorChar))
    }
}
