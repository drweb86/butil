package com.siarheikuchuk.butil.core.ftps

import android.content.Context
import android.os.Build
import com.siarheikuchuk.butil.R
import java.net.NetworkInterface

internal data class ConnectionDetailsAccount(
    val login: String,
    val password: String,
    val folder: String,
    val readOnly: Boolean,
)

internal fun localConnectionHosts(): List<String> {
    val hosts = mutableListOf<String>()
    val ifaces = NetworkInterface.getNetworkInterfaces() ?: return hosts
    for (nic in ifaces) {
        if (!nic.isUp || nic.isLoopback) continue
        // A zone id belongs to this device, so a link-local IPv6 address is listed without one.
        for (addr in nic.inetAddresses) {
            if (addr.isLoopbackAddress || addr.isMulticastAddress) continue
            val host = addr.hostAddress?.substringBefore('%') ?: continue
            if (host !in hosts) hosts += host
        }
    }
    val hostName = Build.MODEL ?: "Android"
    if (hostName.isNotBlank() && hostName !in hosts) hosts += hostName
    return hosts
}

internal fun buildConnectionDetails(
    context: Context,
    port: Int,
    accounts: List<ConnectionDetailsAccount>,
    certificate: LoadedCertificate?,
): String {
    fun s(id: Int) = context.getString(id)
    val hosts = localConnectionHosts()

    val b = StringBuilder()
    fun line(text: String? = null) {
        if (text != null) b.append(text)
        b.append('\n')
    }

    line(s(R.string.connection_details_title))
    line()
    line(s(R.string.connection_details_intro_android))
    line()
    line(s(R.string.connection_details_clients))
    line()
    line(s(R.string.connection_details_fill_fields))
    line()
    line(s(R.string.connection_details_host_title))
    line()
    line(s(R.string.connection_details_host_body))
    line()
    for (host in hosts) line("  $host")
    line()
    line(s(R.string.connection_details_port_title))
    line()
    line(s(R.string.connection_details_port_body))
    line()
    line("  $port")
    line()
    line(s(R.string.connection_details_encryption_title))
    line()
    line(s(R.string.connection_details_encryption_body))
    line()
    line(s(R.string.connection_details_accounts_title))
    line()
    line(s(R.string.connection_details_accounts_body))
    line()
    accounts.forEachIndexed { index, user ->
        val letter = if (index < 26) ('a' + index).toString() else (index + 1).toString()
        val access = s(if (user.readOnly) R.string.connection_details_access_read_only else R.string.connection_details_access_read_write)
        val folder = user.folder.ifBlank { s(R.string.connection_details_folder_unspecified) }
        line(
            "  " + context.getString(
                R.string.connection_details_account_format,
                letter,
                user.login,
                access,
                folder,
            ),
        )
        line()
        line("     ${s(R.string.connection_details_login_label)}     ${user.login}")
        line("     ${s(R.string.connection_details_password_label)}  ${user.password}")
        line()
    }

    if (certificate != null && certificate.isSelfSigned) {
        line(s(R.string.connection_details_cert_title))
        line()
        line(s(R.string.connection_details_cert_body))
        line()
        line("  " + context.getString(R.string.connection_details_cert_sha256_format, certificate.fingerprintSha256))
        line()
        line("  " + context.getString(R.string.connection_details_cert_sha1_format, certificate.fingerprintSha1))
        line()
        line(s(R.string.connection_details_cert_fingerprint_hint))
    }

    return b.toString().trimEnd() + "\n"
}
