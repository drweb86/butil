package com.siarheikuchuk.butil.core.storage

import android.content.Context
import android.net.Uri
import com.siarheikuchuk.butil.R
import androidx.documentfile.provider.DocumentFile
import java.io.File
import java.io.InputStream
import java.nio.file.Files

internal class ListedFile(
    val relativePath: String,
    val length: Long,
    val open: () -> InputStream,
)

/**
 * A local folder is either a Storage Access Framework tree or a filesystem path.
 * Uploaded names are relative to this folder, matching the desktop client.
 */
internal object LocalFolder {
    fun requireDirectory(context: Context, location: String) {
        if (location.isBlank()) throw IllegalArgumentException(context.getString(R.string.error_folder_not_specified))
        if (!isDirectory(context, location)) throw IllegalArgumentException(context.getString(R.string.error_folder_missing))
    }

    fun isDirectory(context: Context, location: String): Boolean {
        val document = document(context, location) ?: return File(location).isDirectory
        return document.isDirectory
    }

    fun listFiles(context: Context, location: String): List<ListedFile> {
        return listRemoteFiles(context, location).map { file ->
            ListedFile(file.relativePath, file.length) { open(context, location, file.relativePath) }
        }
    }

    fun listRemoteFiles(context: Context, location: String): List<RemoteFile> {
        requireDirectory(context, location)
        val document = document(context, location)
        val files = mutableListOf<RemoteFile>()
        if (document != null) {
            walkDocumentFiles(document, "", files)
        } else {
            files += listFileEntries(File(location))
        }
        return files.sortedBy { it.relativePath }
    }

    fun listFolderNames(context: Context, location: String): List<String> {
        requireDirectory(context, location)
        val document = document(context, location)
        if (document != null) {
            return document.listFiles().filter { it.isDirectory }.mapNotNull { it.name }.sorted()
        }
        return File(location).listFiles()?.filter { it.isDirectory }?.map { it.name }?.sorted().orEmpty()
    }

    fun open(context: Context, location: String, relativePath: String): InputStream {
        val relative = RemotePaths.normalizeRelative(relativePath)
        val document = document(context, location)
        if (document != null) {
            val file = findDocument(document, relative) ?: throw IllegalStateException("Cannot read $relative")
            return context.contentResolver.openInputStream(file.uri)
                ?: throw IllegalStateException("Cannot read $relative")
        }
        return resolveInside(location, relative).inputStream()
    }

    fun write(context: Context, location: String, relativePath: String, open: () -> InputStream, modifiedUtcMillis: Long = 0L) {
        requireDirectory(context, location)
        val relative = RemotePaths.normalizeRelative(relativePath)
        val document = document(context, location)
        if (document != null) {
            val file = ensureDocumentFile(document, relative)
            context.contentResolver.openOutputStream(file.uri, "wt")?.use { output ->
                open().use { input -> StorageIo.copy(input, output) }
            } ?: throw IllegalStateException("Cannot write $relative")
            return
        }
        val target = resolveInside(location, relative)
        target.parentFile?.mkdirs()
        target.outputStream().use { output -> open().use { input -> StorageIo.copy(input, output) } }
        if (modifiedUtcMillis > 0) target.setLastModified(modifiedUtcMillis)
    }

    fun delete(context: Context, location: String, relativePath: String) {
        val relative = RemotePaths.normalizeRelative(relativePath)
        val document = document(context, location)
        if (document != null) {
            findDocument(document, relative)?.delete()
            return
        }
        resolveInside(location, relative).delete()
    }

    data class Child(val name: String, val directory: Boolean, val length: Long, val modifiedUtcMillis: Long)

    fun ensureDirectory(context: Context, location: String, relativePath: String) {
        if (relativePath.isBlank()) {
            requireDirectory(context, location)
            return
        }
        val relative = RemotePaths.normalizeRelative(relativePath)
        val rootDocument = document(context, location)
        if (rootDocument == null) {
            resolveInside(location, relative).mkdirs()
            return
        }
        var current: DocumentFile = rootDocument
        for (part in relative.split('/').filter { it.isNotEmpty() }) {
            val existing = current.findFile(part)
            current = when {
                existing == null -> current.createDirectory(part) ?: throw IllegalStateException("Cannot create $part")
                existing.isDirectory -> existing
                else -> throw IllegalStateException("$part is a file.")
            }
        }
    }

    fun describe(context: Context, location: String, relativePath: String): Child? {
        if (relativePath.isBlank()) return Child("", true, 0, 0)
        val relative = RemotePaths.normalizeRelative(relativePath)
        val parent = relative.substringBeforeLast('/', "")
        val name = relative.substringAfterLast('/')
        return children(context, location, parent).firstOrNull { it.name == name }
    }

    fun children(context: Context, location: String, relativePath: String): List<Child> {
        requireDirectory(context, location)
        val relative = RemotePaths.normalizeRelative(relativePath, allowEmpty = true)
        val document = document(context, location)
        if (document != null) {
            val directory = if (relative.isBlank()) document else findDocument(document, relative)
            if (directory == null || !directory.isDirectory) return emptyList()
            return directory.listFiles().mapNotNull { child ->
                val name = child.name ?: return@mapNotNull null
                if (name == "." || name == "..") return@mapNotNull null
                Child(name, child.isDirectory, child.length().coerceAtLeast(0), child.lastModified())
            }
        }
        val directory = resolveInside(location, relative, allowEmpty = true)
        return directory.listFiles().orEmpty().map { child ->
            Child(child.name, child.isDirectory, child.length(), child.lastModified())
        }
    }

    fun exists(context: Context, location: String, relativePath: String): Boolean {
        val relative = RemotePaths.normalizeRelative(relativePath)
        val document = document(context, location)
        if (document != null) return findDocument(document, relative)?.isFile == true
        return resolveInside(location, relative).isFile
    }

    internal fun resolveInside(location: String, relativePath: String, allowEmpty: Boolean = false): File {
        val relative = RemotePaths.normalizeRelative(relativePath, allowEmpty)
        val root = File(location).canonicalFile
        if (relative.isEmpty()) return root
        val target = File(root, relative).canonicalFile
        val rootPath = root.path
        val prefix = if (rootPath.endsWith(File.separator)) rootPath else rootPath + File.separator
        if (target.path != rootPath && !target.path.startsWith(prefix)) {
            throw IllegalArgumentException("Relative path escapes the destination folder.")
        }
        return target
    }

    private fun walkDocumentFiles(directory: DocumentFile, relative: String, into: MutableList<RemoteFile>) {
        for (child in directory.listFiles()) {
            val name = child.name ?: continue
            if (name == "." || name == "..") continue
            val childRelative = if (relative.isEmpty()) name else "$relative/$name"
            if (child.isDirectory) {
                walkDocumentFiles(child, childRelative, into)
            } else if (child.isFile) {
                into += RemoteFile(childRelative, child.length().coerceAtLeast(0), child.lastModified())
            }
        }
    }

    internal fun listFileEntries(root: File): List<RemoteFile> {
        val files = mutableListOf<RemoteFile>()
        walkFileEntries(root, root, files)
        return files
    }

    private fun walkFileEntries(root: File, current: File, into: MutableList<RemoteFile>) {
        for (child in current.listFiles() ?: return) {
            if (isLink(child)) continue
            if (child.isDirectory) {
                walkFileEntries(root, child, into)
            } else if (child.isFile) {
                into += RemoteFile(child.relativeTo(root).invariantSeparatorsPath, child.length(), child.lastModified())
            }
        }
    }

    private fun isLink(file: File): Boolean {
        return try {
            Files.isSymbolicLink(file.toPath())
        } catch (_: Exception) {
            true
        }
    }

    private fun findDocument(root: DocumentFile, relative: String): DocumentFile? {
        var current = root
        for (part in relative.split('/')) {
            if (part.isEmpty()) continue
            current = current.findFile(part) ?: return null
        }
        return current
    }

    private fun ensureDocumentFile(root: DocumentFile, relative: String): DocumentFile {
        val parts = relative.split('/').filter { it.isNotEmpty() }
        var directory = root
        for (part in parts.dropLast(1)) {
            val existing = directory.findFile(part)
            directory = when {
                existing == null -> directory.createDirectory(part)
                    ?: throw IllegalStateException("Cannot create folder $part")
                existing.isDirectory -> existing
                else -> throw IllegalStateException("$part is a file.")
            }
        }
        val name = parts.last()
        directory.findFile(name)?.delete()
        return directory.createFile("application/octet-stream", name)
            ?: throw IllegalStateException("Cannot create $relative")
    }

    fun storage(context: Context, settings: FolderSettings): Storage {
        if (settings.destinationFolder.isBlank()) {
            throw IllegalArgumentException(context.getString(R.string.error_folder_not_specified))
        }
        return FolderStorage(context, settings)
    }

    private fun document(context: Context, location: String): DocumentFile? {
        if (!location.startsWith("content:")) return null
        val uri = Uri.parse(location)
        return DocumentFile.fromTreeUri(context, uri) ?: DocumentFile.fromSingleUri(context, uri)
    }

    private fun length(context: Context, uri: Uri, fallback: Long): Long {
        context.contentResolver.openAssetFileDescriptor(uri, "r")?.use { descriptor ->
            if (descriptor.length >= 0) return descriptor.length
        }
        return fallback
    }
}

private class FolderStorage(
    private val context: Context,
    private val settings: FolderSettings,
) : Storage {
    override fun test(): String? {
        return if (LocalFolder.isDirectory(context, settings.destinationFolder)) {
            null
        } else {
            "Folder does not exist."
        }
    }

    override fun exists(relativeFileName: String): Boolean {
        val relative = RemotePaths.normalizeRelative(relativeFileName)
        val document = rootDocument()
        if (document != null) return find(document, relative)?.isFile == true
        return LocalFolder.resolveInside(settings.destinationFolder, relative).isFile
    }

    override fun upload(relativeFileName: String, length: Long, open: () -> InputStream) {
        val relative = RemotePaths.normalizeRelative(relativeFileName)
        val document = rootDocument()
        if (document != null) {
            val file = ensureFile(document, relative)
            context.contentResolver.openOutputStream(file.uri, "wt")?.use { output ->
                open().use { input -> StorageIo.copy(input, output) }
            } ?: throw IllegalStateException("Cannot write $relative")
            return
        }
        val target = LocalFolder.resolveInside(settings.destinationFolder, relative)
        target.parentFile?.mkdirs()
        val temporary = File(target.parentFile, target.name + ".tmp." + java.util.UUID.randomUUID().toString().replace("-", ""))
        try {
            temporary.outputStream().use { output -> open().use { input -> StorageIo.copy(input, output) } }
            if (target.exists() && !target.delete()) {
                throw IllegalStateException("Cannot replace $relative")
            }
            if (!temporary.renameTo(target)) {
                temporary.copyTo(target, overwrite = true)
                temporary.delete()
            }
        } catch (error: Exception) {
            temporary.delete()
            throw error
        }
    }

    override fun deleteFolder(relativeFolderName: String) {
        val relative = RemotePaths.normalizeRelative(relativeFolderName, allowEmpty = true)
        val document = rootDocument()
        if (document != null) {
            if (relative.isEmpty()) return
            find(document, relative)?.delete()
            return
        }
        LocalFolder.resolveInside(settings.destinationFolder, relative, allowEmpty = true).deleteRecursively()
    }

    override fun download(relativeFileName: String): InputStream {
        val relative = RemotePaths.normalizeRelative(relativeFileName)
        val document = rootDocument()
        if (document != null) {
            val file = find(document, relative) ?: throw IllegalStateException("File does not exist: $relative")
            return context.contentResolver.openInputStream(file.uri)
                ?: throw IllegalStateException("Cannot read $relative")
        }
        return LocalFolder.resolveInside(settings.destinationFolder, relative).inputStream()
    }

    override fun delete(relativeFileName: String) {
        val relative = RemotePaths.normalizeRelative(relativeFileName)
        val document = rootDocument()
        if (document != null) {
            find(document, relative)?.delete()
            return
        }
        LocalFolder.resolveInside(settings.destinationFolder, relative).delete()
    }

    override fun listFiles(): List<RemoteFile> = LocalFolder.listRemoteFiles(context, settings.destinationFolder)

    override fun listFolders(): List<String> = LocalFolder.listFolderNames(context, settings.destinationFolder)

    private fun rootDocument(): DocumentFile? {
        val location = settings.destinationFolder
        if (!location.startsWith("content:")) return null
        val uri = Uri.parse(location)
        return DocumentFile.fromTreeUri(context, uri)
    }

    private fun find(root: DocumentFile, relative: String): DocumentFile? {
        var current = root
        for (part in relative.split('/')) {
            current = current.findFile(part) ?: return null
        }
        return current
    }

    private fun ensureFile(root: DocumentFile, relative: String): DocumentFile {
        val parts = relative.split('/')
        var directory = root
        for (part in parts.dropLast(1)) {
            val existing = directory.findFile(part)
            directory = when {
                existing == null -> directory.createDirectory(part)
                    ?: throw IllegalStateException("Cannot create folder $part")
                existing.isDirectory -> existing
                else -> throw IllegalStateException("$part is a file.")
            }
        }
        val name = parts.last()
        directory.findFile(name)?.delete()
        return directory.createFile("application/octet-stream", name)
            ?: throw IllegalStateException("Cannot create $relative")
    }
}

private val File.invariantSeparatorsPath: String
    get() = path.replace(File.separatorChar, '/')
