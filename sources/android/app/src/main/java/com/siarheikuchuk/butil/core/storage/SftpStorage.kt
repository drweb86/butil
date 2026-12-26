package com.siarheikuchuk.butil.core.storage

import net.schmizz.sshj.SSHClient
import net.schmizz.sshj.sftp.FileAttributes
import net.schmizz.sshj.sftp.FileMode
import net.schmizz.sshj.sftp.OpenMode
import net.schmizz.sshj.sftp.Response
import net.schmizz.sshj.sftp.SFTPClient
import net.schmizz.sshj.sftp.SFTPException
import net.schmizz.sshj.transport.verification.HostKeyVerifier
import net.schmizz.sshj.userauth.keyprovider.KeyProvider
import net.schmizz.sshj.userauth.method.AuthMethod
import net.schmizz.sshj.userauth.method.AuthPassword
import net.schmizz.sshj.userauth.method.AuthPublickey
import net.schmizz.sshj.userauth.password.PasswordFinder
import net.schmizz.sshj.userauth.password.Resource
import net.schmizz.sshj.common.Buffer
import org.bouncycastle.jce.provider.BouncyCastleProvider
import java.io.InputStream
import java.security.MessageDigest
import java.security.PublicKey
import java.security.Security
import android.content.Context
import com.siarheikuchuk.butil.R
import java.util.EnumSet

internal class SftpStorage(
    private val context: Context,
    private val settings: SftpSettings,
    private val testingConnection: Boolean,
    private val keyFile: String? = settings.keyFile,
) : Storage {
    private val ssh = SSHClient()
    private val sftp: SFTPClient

    init {
        validate()
        sftp = connect()
    }

    override fun test(): String? {
        return try {
            sftp.ls(settings.folder)
            null
        } catch (error: Exception) {
            if (!sftp.statExistence(settings.folder).let { it != null }) {
                context.getString(R.string.error_folder_missing)
            } else {
                error.message ?: error.toString()
            }
        }
    }

    override fun exists(relativeFileName: String): Boolean {
        val path = remote(relativeFileName)
        ensureParentsDoNotFollowSymlinks(path)
        return lstatOrNull(path) != null
    }

    override fun upload(relativeFileName: String, length: Long, open: () -> InputStream) {
        val path = remote(relativeFileName)
        ensureParentsDoNotFollowSymlinks(path)
        val existing = lstatOrNull(path)
        if (existing?.type == FileMode.Type.SYMLINK) {
            throw IllegalArgumentException("SFTP path is a symbolic link.")
        }
        val parent = path.substringBeforeLast('/', "")
        if (parent.isNotEmpty()) mkdirsWithoutFollowingSymlinks(parent)
        if (existing != null) sftp.rm(path)
        sftp.open(path, EnumSet.of(OpenMode.WRITE, OpenMode.CREAT, OpenMode.TRUNC)).use { file ->
            open().use { input ->
                val buffer = ByteArray(1024 * 128)
                var offset = 0L
                while (true) {
                    val read = input.read(buffer)
                    if (read < 0) break
                    file.write(offset, buffer, 0, read)
                    offset += read
                }
            }
        }
    }

    override fun deleteFolder(relativeFolderName: String) {
        val path = remote(relativeFolderName)
        ensureDoesNotFollowSymlinks(path)
        deleteRecursive(path)
    }

    override fun download(relativeFileName: String): InputStream {
        val path = remote(relativeFileName)
        ensureDoesNotFollowSymlinks(path)
        val file = sftp.open(path, EnumSet.of(OpenMode.READ))
        val size = sftp.lstat(path).size
        return object : InputStream() {
            private var offset = 0L
            override fun read(): Int {
                val one = ByteArray(1)
                val read = read(one, 0, 1)
                return if (read < 0) -1 else one[0].toInt() and 0xFF
            }

            override fun read(b: ByteArray, off: Int, len: Int): Int {
                if (offset >= size) return -1
                val read = file.read(offset, b, off, len)
                if (read <= 0) return -1
                offset += read
                return read
            }

            override fun close() {
                file.close()
            }
        }
    }

    override fun delete(relativeFileName: String) {
        val path = remote(relativeFileName)
        ensureParentsDoNotFollowSymlinks(path)
        if (lstatOrNull(path) != null) sftp.rm(path)
    }

    override fun listFiles(): List<RemoteFile> {
        val root = settings.folder.trim().trimEnd('/').ifBlank { "/" }
        val files = mutableListOf<RemoteFile>()
        walk(root, "", files)
        return files.sortedBy { it.relativePath }
    }

    override fun listFolders(): List<String> {
        val root = settings.folder.trim().trimEnd('/').ifBlank { "/" }
        return sftp.ls(root)
            .filter { it.isDirectory && it.attributes.type != FileMode.Type.SYMLINK && it.name != "." && it.name != ".." }
            .map { it.name }
            .sorted()
    }

    private fun walk(absolute: String, relative: String, into: MutableList<RemoteFile>) {
        val entries = try {
            sftp.ls(absolute)
        } catch (_: Exception) {
            return
        }
        for (entry in entries) {
            if (entry.name == "." || entry.name == "..") continue
            val childRelative = if (relative.isEmpty()) entry.name else "$relative/${entry.name}"
            val childAbsolute = if (absolute.endsWith("/")) absolute + entry.name else "$absolute/${entry.name}"
            if (entry.attributes.type == FileMode.Type.SYMLINK) {
                continue
            } else if (entry.isDirectory) {
                walk(childAbsolute, childRelative, into)
            } else {
                val modified = entry.attributes.mtime * 1000L
                into += RemoteFile(childRelative, entry.attributes.size, modified)
            }
        }
    }

    override fun close() {
        try {
            sftp.close()
        } catch (_: Exception) {
        }
        try {
            ssh.disconnect()
        } catch (_: Exception) {
        }
    }

    private fun validate() {
        if (settings.host.isBlank()) throw IllegalArgumentException(context.getString(R.string.error_server_name))
        if (settings.port < 0 || settings.port > 65535) throw IllegalArgumentException(context.getString(R.string.error_port_invalid))
        if (settings.user.isBlank()) throw IllegalArgumentException(context.getString(R.string.error_user_not_specified))
        if (settings.password.isNullOrBlank() && keyFile.isNullOrBlank()) {
            throw IllegalArgumentException(context.getString(R.string.error_sftp_password_and_key))
        }
        if (!testingConnection && settings.fingerPrintSha256.isBlank()) {
            throw IllegalArgumentException(context.getString(R.string.error_fingerprint_missing))
        }
        if (settings.folder.isBlank()) throw IllegalArgumentException(context.getString(R.string.error_folder_not_specified))
        if (settings.folder == "/") {
            throw IllegalArgumentException(context.getString(R.string.error_sftp_folder_root))
        }
        if (!settings.folder.startsWith("/")) throw IllegalArgumentException(context.getString(R.string.error_sftp_folder_prefix))
        if (settings.folder.endsWith("/")) throw IllegalArgumentException(context.getString(R.string.error_sftp_folder_suffix))
    }

    private fun connect(): SFTPClient {
        // Android's built-in provider named "BC" has no X25519. SSHJ keeps that name and
        // then fails the handshake. Replace it with the bundled provider before connecting.
        val current = Security.getProvider(BouncyCastleProvider.PROVIDER_NAME)
        if (current !is BouncyCastleProvider) {
            Security.removeProvider(BouncyCastleProvider.PROVIDER_NAME)
            Security.addProvider(BouncyCastleProvider())
        }
        ssh.connectTimeout = 30_000
        ssh.addHostKeyVerifier(fingerprintVerifier())
        val port = if (settings.port == 0) 22 else settings.port
        ssh.connect(settings.host, port)
        val methods = mutableListOf<AuthMethod>()
        if (!keyFile.isNullOrBlank()) {
            methods += AuthPublickey(loadKey())
        }
        if (!settings.password.isNullOrBlank()) {
            val password = settings.password!!
            methods += AuthPassword(object : PasswordFinder {
                override fun reqPassword(resource: Resource<*>?): CharArray = password.toCharArray()
                override fun shouldRetry(resource: Resource<*>?): Boolean = false
            })
        }
        ssh.auth(settings.user, methods)
        return ssh.newSFTPClient()
    }

    private fun loadKey(): KeyProvider {
        val location = keyFile!!
        if (location.startsWith("content:") || location.startsWith("file:")) {
            throw IllegalArgumentException("Key file must be readable as a local file path passed to the storage.")
        }
        return ssh.loadKeys(location)
    }

    private fun fingerprintVerifier(): HostKeyVerifier {
        return object : HostKeyVerifier {
            override fun verify(hostname: String?, port: Int, key: PublicKey?): Boolean {
                if (key == null) return false
                val fingerprint = fingerprint(key)
                val expected = settings.fingerPrintSha256
                if (testingConnection && expected.isBlank()) {
                    settings.fingerPrintSha256 = fingerprint
                }
                return fingerprintsMatch(expected, fingerprint)
            }

            override fun findExistingAlgorithms(hostname: String?, port: Int): MutableList<String> = mutableListOf()
        }
    }

    private fun remote(relative: String): String = RemotePaths.combine(settings.folder, relative)

    private fun deleteRecursive(path: String) {
        val entries = try {
            sftp.ls(path)
        } catch (_: Exception) {
            return
        }
        for (entry in entries) {
            if (entry.name == "." || entry.name == "..") continue
            val child = if (path.endsWith("/")) path + entry.name else "$path/${entry.name}"
            when {
                entry.attributes.type == FileMode.Type.SYMLINK -> sftp.rm(child)
                entry.isDirectory -> deleteRecursive(child)
                else -> sftp.rm(child)
            }
        }
        sftp.rmdir(path)
    }

    private fun mkdirsWithoutFollowingSymlinks(path: String) {
        val root = configuredRoot()
        if (path == root) return
        ensureParentsDoNotFollowSymlinks(path)
        val existing = lstatOrNull(path)
        if (existing != null) {
            if (existing.type == FileMode.Type.SYMLINK) {
                throw IllegalArgumentException("SFTP path is a symbolic link.")
            }
            return
        }
        val parent = path.substringBeforeLast('/', "")
        if (parent.isNotEmpty() && parent != path) mkdirsWithoutFollowingSymlinks(parent)
        sftp.mkdir(path)
    }

    private fun ensureDoesNotFollowSymlinks(path: String) {
        walkPathComponents(path, includeLast = true)
    }

    private fun ensureParentsDoNotFollowSymlinks(path: String) {
        walkPathComponents(path, includeLast = false)
    }

    private fun walkPathComponents(path: String, includeLast: Boolean) {
        val root = configuredRoot()
        if (path == root) return
        val prefix = "$root/"
        if (!path.startsWith(prefix)) {
            throw IllegalArgumentException("Relative path escapes the destination folder.")
        }
        val parts = path.removePrefix(prefix).split('/').filter { it.isNotEmpty() }
        val lastIndex = if (includeLast) parts.size else parts.size - 1
        var current = root
        for (index in 0 until lastIndex) {
            current = "$current/${parts[index]}"
            val attributes = lstatOrNull(current) ?: return
            if (attributes.type == FileMode.Type.SYMLINK) {
                throw IllegalArgumentException("SFTP path is a symbolic link.")
            }
        }
    }

    private fun configuredRoot(): String = settings.folder.replace('\\', '/').trim().trim('/')

    private fun lstatOrNull(path: String): FileAttributes? {
        return try {
            sftp.lstat(path)
        } catch (error: SFTPException) {
            if (error.statusCode == Response.StatusCode.NO_SUCH_FILE) null else throw error
        }
    }

    companion object {
        fun fingerprint(key: PublicKey): String {
            val buffer = Buffer.PlainBuffer()
            buffer.putPublicKey(key)
            val hash = MessageDigest.getInstance("SHA-256").digest(buffer.compactData)
            return java.util.Base64.getEncoder().encodeToString(hash).trimEnd('=')
        }

        fun fingerprintsMatch(expected: String, actual: String): Boolean {
            if (expected.isBlank()) return false
            return normalize(expected) == normalize(actual)
        }

        private fun normalize(value: String): String {
            return value.trim()
                .removePrefix("SHA256:")
                .removePrefix("sha256:")
                .trimEnd('=')
                .lowercase()
        }
    }
}
