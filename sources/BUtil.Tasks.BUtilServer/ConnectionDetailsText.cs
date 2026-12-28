using BUtil.Core.Localization;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace BUtil.Core.TasksTree.BUtilServer.Server;

internal sealed class ConnectionDetailsAccount
{
    public required string Login { get; init; }
    public required string Password { get; init; }
    public required string Folder { get; init; }
    public required bool ReadOnly { get; init; }
}

internal sealed class ConnectionDetailsInput
{
    public required IReadOnlyList<string> Hosts { get; init; }
    public required string Port { get; init; }
    public required IReadOnlyList<ConnectionDetailsAccount> Accounts { get; init; }
    public bool IsSelfSigned { get; init; }
    public string? Sha256 { get; init; }
    public string? Sha1 { get; init; }
}

internal static class ConnectionDetailsText
{
    // A zone id belongs to this machine, so a link-local IPv6 address is listed without one.
    public static IReadOnlyList<string> CollectHostValues(string? hostName, string? listenAddress = null)
    {
        var hosts = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wildcard = IsWildcard(listenAddress);
        foreach (var nic in NetworkHelper.GetMyLocalIps())
        {
            foreach (var addr in nic.Addresses)
            {
                var normalized = Normalize(addr);
                if (IPAddress.IsLoopback(normalized) || normalized.IsIPv6Multicast)
                    continue;
                if (!wildcard && !SameAddress(listenAddress, normalized))
                    continue;
                var value = normalized.ToString();
                if (seen.Add(value))
                    hosts.Add(value);
            }
        }

        if (!wildcard && hosts.Count == 0 && listenAddress is not null && seen.Add(listenAddress.Trim()))
            hosts.Add(listenAddress.Trim());

        if (wildcard && !string.IsNullOrWhiteSpace(hostName) && seen.Add(hostName))
            hosts.Add(hostName);

        return hosts;
    }

    public static string FormatFingerprint(X509Certificate2 certificate, HashAlgorithmName algorithm)
    {
        var hex = certificate.GetCertHashString(algorithm).ToUpperInvariant();
        var pairs = new string[hex.Length / 2];
        for (var i = 0; i < pairs.Length; i++)
            pairs[i] = hex.Substring(i * 2, 2);
        return string.Join(":", pairs);
    }

    public static string Build(ConnectionDetailsInput input)
    {
        var b = new StringBuilder();
        void Line(string? text = null)
        {
            if (text != null)
                b.Append(text);
            b.Append('\n');
        }

        Line(Resources.ConnectionDetailsTitle);
        Line();
        Line(Resources.ConnectionDetailsIntroDesktop);
        Line();
        Line(Resources.ConnectionDetailsClients);
        Line();
        Line(Resources.ConnectionDetailsFillFields);
        Line();
        Line(Resources.ConnectionDetailsHostTitle);
        Line();
        Line(Resources.ConnectionDetailsHostBody);
        Line();
        foreach (var host in input.Hosts)
            Line("  " + host);
        Line();
        Line(Resources.ConnectionDetailsPortTitle);
        Line();
        Line(Resources.ConnectionDetailsPortBody);
        Line();
        Line("  " + input.Port);
        Line();
        Line(Resources.ConnectionDetailsEncryptionTitle);
        Line();
        Line(Resources.ConnectionDetailsEncryptionBody);
        Line();
        Line(Resources.ConnectionDetailsAccountsTitle);
        Line();
        Line(Resources.ConnectionDetailsAccountsBody);
        Line();
        for (var i = 0; i < input.Accounts.Count; i++)
        {
            var account = input.Accounts[i];
            var letter = i < 26 ? ((char)('a' + i)).ToString() : (i + 1).ToString();
            var access = account.ReadOnly ? Resources.ConnectionDetailsAccessReadOnly : Resources.ConnectionDetailsAccessReadWrite;
            var folder = string.IsNullOrWhiteSpace(account.Folder) ? Resources.ConnectionDetailsFolderUnspecified : account.Folder;
            Line("  " + string.Format(Resources.ConnectionDetailsAccountFormat, letter, account.Login, access, folder));
            Line();
            Line($"     {Resources.ConnectionDetailsLoginLabel}     {account.Login}");
            Line($"     {Resources.ConnectionDetailsPasswordLabel}  {account.Password}");
            Line();
        }

        if (input.IsSelfSigned
            && !string.IsNullOrWhiteSpace(input.Sha256)
            && !string.IsNullOrWhiteSpace(input.Sha1))
        {
            Line(Resources.ConnectionDetailsCertTitle);
            Line();
            Line(Resources.ConnectionDetailsCertBody);
            Line();
            Line("  " + string.Format(Resources.ConnectionDetailsCertSha256Format, input.Sha256));
            Line();
            Line("  " + string.Format(Resources.ConnectionDetailsCertSha1Format, input.Sha1));
            Line();
            Line(Resources.ConnectionDetailsCertFingerprintHint);
        }

        return b.ToString().TrimEnd() + "\n";
    }

    private static bool IsWildcard(string? listenAddress)
    {
        var text = (listenAddress ?? "").Trim();
        return text.Length == 0 || text is "0.0.0.0" or "::" or "::0";
    }

    private static bool SameAddress(string? listenAddress, IPAddress address)
    {
        return IPAddress.TryParse(listenAddress, out var bound) && Normalize(bound).Equals(address);
    }

    private static IPAddress Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            address = new IPAddress(address.GetAddressBytes());
        return address;
    }
}
