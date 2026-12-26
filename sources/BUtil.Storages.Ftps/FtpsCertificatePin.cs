using BUtil.Tls;

namespace BUtil.Storages.Ftps;

internal static class FtpsCertificatePin
{
    public static bool Matches(string? trustedCertificate, string receivedCertificate) =>
        CertificatePin.Matches(trustedCertificate, receivedCertificate);
}
