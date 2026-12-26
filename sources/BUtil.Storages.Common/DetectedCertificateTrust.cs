using BUtil.Core.Localization;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Core.Storages;

/// <summary>
/// Copies a certificate detected during a storage test into the form and
/// builds the fingerprint text the user must verify before saving.
/// </summary>
public static class DetectedCertificateTrust
{
    public static string? TryApply(
        string? detectedCertificate,
        IReadOnlyDictionary<string, string?> currentValues,
        out IReadOnlyDictionary<string, string?>? updatedValues)
    {
        updatedValues = null;
        if (string.IsNullOrWhiteSpace(detectedCertificate))
            return null;

        var current = currentValues.GetValueOrDefault("certificate");
        if (detectedCertificate.Equals(current, StringComparison.OrdinalIgnoreCase))
            return null;

        updatedValues = new Dictionary<string, string?> { ["certificate"] = detectedCertificate };
        return BuildCertInfo(detectedCertificate);
    }

    private static string BuildCertInfo(string trustedCertificate)
    {
        var lines = new List<string>
        {
            Resources.TrustDetected_Certificate_Title,
            Resources.TrustDetected_Ftps_Instruction,
        };

        try
        {
            var certBytes = Convert.FromHexString(trustedCertificate);
            using var cert = X509CertificateLoader.LoadCertificate(certBytes);
            lines.Add(string.Empty);
            lines.Add(Resources.TrustDetected_ParsedCertificate_Header);
            lines.Add(string.Format(Resources.TrustDetected_Label_FingerprintSha256, FormatFingerprint(cert, HashAlgorithmName.SHA256)));
            lines.Add(string.Empty);
            lines.Add(string.Format(Resources.TrustDetected_Label_FingerprintSha1, FormatFingerprint(cert, HashAlgorithmName.SHA1)));
        }
        catch (Exception ex)
        {
            lines.Add(string.Empty);
            lines.Add(string.Format(Resources.TrustDetected_CertificateParseWarning, ex.Message));
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string FormatFingerprint(X509Certificate2 cert, HashAlgorithmName algorithm)
    {
        var hex = cert.GetCertHashString(algorithm);
        var pairs = new string[hex.Length / 2];
        for (var i = 0; i < pairs.Length; i++)
            pairs[i] = hex.Substring(i * 2, 2);
        return string.Join(":", pairs);
    }
}
