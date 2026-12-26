using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tls;

/// <summary>
/// HTTPS certificate checks for transports that use <see cref="HttpClient"/>.
/// Operating-system trust stays in place, and the bundled extra roots are accepted
/// when the certificate also matches the request host.
/// </summary>
public static class ExtraRootHttp
{
    public static HttpClientHandler CreateHandler() => new()
    {
        ServerCertificateCustomValidationCallback = Validate,
    };

    public static HttpClientHandler CreateHandler(HttpCertificateTrust trust) => new()
    {
        ServerCertificateCustomValidationCallback = trust.ValidateHttp,
    };

    public static bool Validate(
        HttpRequestMessage request,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (ServerCertificateTrust.IsTrustedByOperatingSystem(errors))
            return true;

        var host = request.RequestUri?.IdnHost ?? request.RequestUri?.Host;
        return ServerCertificateTrust.IsTrustedByExtraRoots(certificate, chain, host);
    }
}
