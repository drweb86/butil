using System.Security.Cryptography;

namespace BUtil.Tls;

/// <summary>
/// Exact leaf-certificate pin. The stored value is the DER bytes as hex,
/// matching the FTPS trusted-certificate field.
/// </summary>
public static class CertificatePin
{
    public static bool Matches(string? trustedCertificate, string? receivedCertificate)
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
