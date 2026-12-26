package com.siarheikuchuk.butil.core.storage

import com.siarheikuchuk.butil.core.tls.TlsCertificatePin
import java.io.InputStream
import java.time.Instant
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.util.Base64

internal class AzureBlobStorage(
    private val settings: AzureBlobSettings,
    autodetect: Boolean = false,
) : Storage {
    private val pin = TlsCertificatePin(
        trustedCertificate = { settings.trustedCertificate },
        remember = { settings.trustedCertificate = it },
        autodetect = autodetect,
    )
    init {
        if (settings.accountName.isBlank()) throw IllegalArgumentException("Account name is not specified.")
        if (!ACCOUNT_NAME.matches(settings.accountName)) throw IllegalArgumentException("Account name is invalid.")
        if (settings.accountKey.isBlank()) throw IllegalArgumentException("Account key is not specified.")
        if (settings.containerName.isBlank()) throw IllegalArgumentException("Container name is not specified.")
        if (!CONTAINER_NAME.matches(settings.containerName) || settings.containerName.contains("--")) {
            throw IllegalArgumentException("Container name is invalid.")
        }
        if (settings.pathPrefix.isNotBlank()) RemotePaths.normalizeRelative(settings.pathPrefix)
    }

    override fun test(): String? {
        return try {
            val result = call("GET", "", mapOf("restype" to "container"), null, null, null)
            if (result.successful()) null else "Azure Blob test failed (HTTP ${result.code}): ${result.text()}"
        } catch (error: Exception) {
            error.message ?: error.toString()
        }
    }

    override fun exists(relativeFileName: String): Boolean {
        val result = call("HEAD", key(relativeFileName), emptyMap(), null, null, null)
        if (result.code == 404) return false
        if (result.successful()) return true
        throw IllegalStateException("Azure HEAD failed (HTTP ${result.code}): ${result.text()}")
    }

    override fun upload(relativeFileName: String, length: Long, open: () -> InputStream) {
        val blob = key(relativeFileName)
        if (length in 0 until SINGLE_PUT_LIMIT) {
            val result = call("PUT", blob, emptyMap(), "application/octet-stream", length, open, extra = mapOf("x-ms-blob-type" to "BlockBlob"))
            if (!result.successful()) throw IllegalStateException("Azure upload failed (HTTP ${result.code}): ${result.text()}")
            return
        }
        uploadBlocks(blob, open)
    }

    override fun download(relativeFileName: String): InputStream = openDownload("GET", key(relativeFileName))

    override fun delete(relativeFileName: String) {
        val deleted = call("DELETE", key(relativeFileName), emptyMap(), null, null, null)
        if (!deleted.successful() && deleted.code != 404) {
            throw IllegalStateException("Azure delete failed (HTTP ${deleted.code}): ${deleted.text()}")
        }
    }

    override fun listFiles(): List<RemoteFile> {
        val prefix = key(null).trim('/')
        val root = if (prefix.isEmpty()) "" else "$prefix/"
        val files = mutableListOf<RemoteFile>()
        var marker: String? = null
        while (true) {
            val query = linkedMapOf("comp" to "list", "restype" to "container")
            if (root.isNotEmpty()) query["prefix"] = root
            if (marker != null) query["marker"] = marker
            val listed = callBody("GET", "", query)
            if (!listed.successful()) throw IllegalStateException("Azure list failed (HTTP ${listed.code}): ${listed.text()}")
            val xml = listed.text()
            val blocks = Regex("(?s)<Blob>(.*?)</Blob>").findAll(xml)
            for (block in blocks) {
                val body = block.groupValues[1]
                val name = Regex("<Name>(.*?)</Name>").find(body)?.groupValues?.get(1)?.let(::unescape) ?: continue
                if (!name.startsWith(root) || name.endsWith("/")) continue
                val relative = name.removePrefix(root)
                val size = Regex("<Content-Length>(\\d+)</Content-Length>").find(body)?.groupValues?.get(1)?.toLongOrNull() ?: 0L
                val modifiedText = Regex("<Last-Modified>(.*?)</Last-Modified>").find(body)?.groupValues?.get(1).orEmpty()
                val millis = runCatching {
                    java.time.ZonedDateTime.parse(modifiedText, DateTimeFormatter.RFC_1123_DATE_TIME).toInstant().toEpochMilli()
                }.getOrDefault(0L)
                files += RemoteFile(relative, size, millis)
            }
            val next = Regex("<NextMarker>(.*?)</NextMarker>").find(xml)?.groupValues?.get(1)?.let(::unescape)
            if (next.isNullOrBlank()) break
            marker = next
        }
        return files.sortedBy { it.relativePath }
    }

    override fun listFolders(): List<String> {
        val prefix = key(null).trim('/')
        val root = if (prefix.isEmpty()) "" else "$prefix/"
        val query = linkedMapOf("comp" to "list", "delimiter" to "/", "restype" to "container")
        if (root.isNotEmpty()) query["prefix"] = root
        val listed = callBody("GET", "", query)
        if (!listed.successful()) return emptyList()
        return Regex("<Name>(.*?)</Name>").findAll(listed.text()).map { unescape(it.groupValues[1]) }
            .filter { it.startsWith(root) }
            .map { it.removePrefix(root).trim('/') }
            .filter { it.isNotEmpty() && !it.contains('/') }
            .distinct()
            .sorted()
            .toList()
    }

    private fun callBody(method: String, blob: String, query: Map<String, String>): HttpResult {
        val signed = signedCall(method, blob, query, null, null, emptyMap())
        return HttpStreams.openBody(method, signed.url, signed.headers, pin = pin)
    }

    private fun openDownload(method: String, blob: String): InputStream {
        val signed = signedCall(method, blob, emptyMap(), null, null, emptyMap())
        return HttpStreams.openDownload(method, signed.url, signed.headers, pin)
    }

    override fun deleteFolder(relativeFolderName: String) {
        val prefix = key(relativeFolderName).trim('/') + "/"
        val listed = call("GET", "", mapOf("restype" to "container", "comp" to "list", "prefix" to prefix), null, null, null)
        if (!listed.successful()) throw IllegalStateException("Azure list failed (HTTP ${listed.code}): ${listed.text()}")
        val names = Regex("<Name>(.*?)</Name>").findAll(listed.text()).map { unescape(it.groupValues[1]) }
        for (name in names) {
            if (!name.startsWith(prefix)) continue
            val deleted = call("DELETE", name, emptyMap(), null, null, null)
            if (!deleted.successful() && deleted.code != 404) {
                throw IllegalStateException("Azure delete failed (HTTP ${deleted.code}): ${deleted.text()}")
            }
        }
    }

    private fun uploadBlocks(blob: String, open: () -> InputStream) {
        val ids = mutableListOf<String>()
        open().use { input ->
            val buffer = ByteArray(BLOCK_SIZE)
            var index = 0
            while (true) {
                val read = input.read(buffer)
                if (read < 0) break
                if (read == 0) continue
                val id = Base64.getEncoder().encodeToString("block-%06d".format(index).toByteArray(Charsets.US_ASCII))
                val chunk = buffer.copyOf(read)
                val result = call(
                    "PUT",
                    blob,
                    mapOf("comp" to "block", "blockid" to id),
                    "application/octet-stream",
                    read.toLong(),
                    { chunk.inputStream() },
                )
                if (!result.successful()) throw IllegalStateException("Azure block upload failed (HTTP ${result.code}): ${result.text()}")
                ids += id
                index++
            }
        }
        val xml = buildString {
            append("<?xml version=\"1.0\" encoding=\"utf-8\"?><BlockList>")
            ids.forEach { append("<Latest>").append(it).append("</Latest>") }
            append("</BlockList>")
        }.toByteArray(Charsets.UTF_8)
        val committed = call(
            "PUT",
            blob,
            mapOf("comp" to "blocklist"),
            "application/xml",
            xml.size.toLong(),
            { xml.inputStream() },
        )
        if (!committed.successful()) {
            throw IllegalStateException("Azure block list failed (HTTP ${committed.code}): ${committed.text()}")
        }
    }

    private fun key(relative: String?): String {
        val normalized = if (relative.isNullOrEmpty()) "" else RemotePaths.normalizeRelative(relative)
        val prefix = if (settings.pathPrefix.isBlank()) "" else RemotePaths.normalizeRelative(settings.pathPrefix)
        if (prefix.isEmpty()) return normalized
        return if (normalized.isEmpty()) prefix else "$prefix/$normalized"
    }

    private data class Signed(val url: String, val headers: Map<String, String>)

    private fun signedCall(
        method: String,
        blob: String,
        query: Map<String, String>,
        contentType: String?,
        length: Long?,
        extra: Map<String, String>,
    ): Signed {
        val date = DateTimeFormatter.RFC_1123_DATE_TIME.withZone(ZoneOffset.UTC).format(Instant.now())
        val versionHeaders = linkedMapOf(
            "x-ms-date" to date,
            "x-ms-version" to "2021-08-06",
        )
        versionHeaders.putAll(extra)
        val encodedBlob = if (blob.isEmpty()) "" else "/" + RemotePaths.encodeSegments(blob)
        val resourcePath = "/${RemotePaths.encodeSegments(settings.containerName)}$encodedBlob"
        val authorization = AzureSharedKey.authorization(
            method = method,
            account = settings.accountName,
            accountKey = settings.accountKey,
            resourcePath = resourcePath,
            query = query,
            headers = versionHeaders,
            contentLength = length,
            contentType = contentType,
        )
        val headers = versionHeaders.toMutableMap()
        headers["Authorization"] = authorization
        if (contentType != null) headers["Content-Type"] = contentType
        val queryText = query.entries.joinToString("&") { (name, value) ->
            "${AwsSigV4.encode(name)}=${AwsSigV4.encode(value)}"
        }
        val url = "https://${settings.accountName}.blob.core.windows.net$resourcePath" +
            if (queryText.isEmpty()) "" else "?$queryText"
        return Signed(url, headers)
    }

    private fun call(
        method: String,
        blob: String,
        query: Map<String, String>,
        contentType: String?,
        length: Long?,
        open: (() -> InputStream)?,
        extra: Map<String, String> = emptyMap(),
    ): HttpResult {
        val signed = signedCall(method, blob, query, contentType, length, extra)
        return HttpStreams.open(method, signed.url, signed.headers, streamBody = open, streamLength = length ?: -1, pin = pin)
    }

    private fun unescape(value: String): String {
        return value.replace("&amp;", "&").replace("&lt;", "<").replace("&gt;", ">")
    }

    companion object {
        private const val BLOCK_SIZE = 8 * 1024 * 1024
        private const val SINGLE_PUT_LIMIT = 64L * 1024 * 1024
        private val ACCOUNT_NAME = Regex("^[a-z0-9]{3,24}$")
        private val CONTAINER_NAME = Regex("^[a-z0-9](?:[a-z0-9-]{1,61}[a-z0-9])?$")
    }
}
