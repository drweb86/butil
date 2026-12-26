using System.Globalization;
using System.Net;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tls;

public static class CertificateHostMatch
{
    public static bool Matches(X509Certificate2 certificate, string host)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (string.IsNullOrWhiteSpace(host))
            return false;

        var trimmed = host.Trim().Trim('[', ']').TrimEnd('.');
        if (trimmed.Length == 0)
            return false;

        if (IPAddress.TryParse(trimmed, out var address))
            return MatchesIp(certificate, address);

        string asciiHost;
        try
        {
            asciiHost = new IdnMapping().GetAscii(trimmed);
        }
        catch (ArgumentException)
        {
            return false;
        }

        var dnsNames = DnsNames(certificate);
        if (dnsNames.Count > 0)
            return dnsNames.Any(name => DnsMatches(asciiHost, name));

        var commonName = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        return !string.IsNullOrWhiteSpace(commonName) && DnsMatches(asciiHost, commonName);
    }

    private static bool MatchesIp(X509Certificate2 certificate, IPAddress address)
    {
        foreach (var candidate in IpAddresses(certificate))
        {
            if (candidate.Equals(address))
                return true;
        }

        return false;
    }

    private static List<string> DnsNames(X509Certificate2 certificate)
    {
        var names = new List<string>();
        if (!TryGetSan(certificate, out var san))
            return names;

        foreach (var name in san.EnumerateDnsNames())
            names.Add(name);
        return names;
    }

    private static List<IPAddress> IpAddresses(X509Certificate2 certificate)
    {
        var addresses = new List<IPAddress>();
        if (!TryGetSan(certificate, out var san))
            return addresses;

        foreach (var address in san.EnumerateIPAddresses())
            addresses.Add(address);
        return addresses;
    }

    private static bool TryGetSan(X509Certificate2 certificate, out X509SubjectAlternativeNameExtension san)
    {
        foreach (var extension in certificate.Extensions)
        {
            if (extension is X509SubjectAlternativeNameExtension typed)
            {
                san = typed;
                return true;
            }

            if (extension.Oid?.Value == "2.5.29.17")
            {
                san = new X509SubjectAlternativeNameExtension(extension.RawData, extension.Critical);
                return true;
            }
        }

        san = null!;
        return false;
    }

    private static bool DnsMatches(string host, string pattern)
    {
        var expected = host.Trim().TrimEnd('.').ToLowerInvariant();
        string candidate;
        try
        {
            candidate = new IdnMapping().GetAscii(pattern.Trim().TrimEnd('.')).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            candidate = pattern.Trim().TrimEnd('.').ToLowerInvariant();
        }

        if (candidate.Length == 0 || candidate == "*")
            return false;
        if (!candidate.StartsWith("*.", StringComparison.Ordinal))
            return expected == candidate;

        var suffix = candidate[1..];
        if (!expected.EndsWith(suffix, StringComparison.Ordinal))
            return false;

        var prefix = expected[..^suffix.Length];
        return prefix.Length > 0 && !prefix.Contains('.');
    }
}
