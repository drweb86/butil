using System;
using System.Security.Cryptography;

namespace BUtil.Storages.Ftps;

internal static class FtpsCertificatePin
{
    public static bool Matches(string? trustedCertificate, string receivedCertificate)
    {
        if (string.IsNullOrWhiteSpace(trustedCertificate) || string.IsNullOrWhiteSpace(receivedCertificate))
            return false;

        byte[] trustedBytes;
        byte[] receivedBytes;
        try
        {
            trustedBytes = Convert.FromHexString(trustedCertificate.Trim());
            receivedBytes = Convert.FromHexString(receivedCertificate.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        return trustedBytes.Length == receivedBytes.Length &&
            CryptographicOperations.FixedTimeEquals(trustedBytes, receivedBytes);
    }
}
