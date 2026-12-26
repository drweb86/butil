using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tls;

/// <summary>
/// HTTPS certificate checks for one storage connection.
/// Operating-system trust stays first, then the bundled extra roots with a
/// hostname check, then an exact leaf pin. A matching pin is accepted even
/// when the hostname does not match, the same way FTPS trusts a self-signed
/// NAS certificate. On autodetect the received leaf is remembered and the
/// connection is still rejected until the user saves and retries.
/// </summary>
public sealed class HttpCertificateTrust
{
    private readonly string? _trustedCertificate;
    private readonly bool _autodetect;
    private readonly Action<string>? _log;

    public HttpCertificateTrust(string? trustedCertificate, bool autodetect, Action<string>? log = null)
    {
        _trustedCertificate = trustedCertificate;
        _autodetect = autodetect;
        _log = log;
    }

    public string? DetectedCertificate { get; private set; }

    public bool ValidateHttp(
        HttpRequestMessage request,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        var host = request.RequestUri?.IdnHost ?? request.RequestUri?.Host;
        return Validate(certificate, chain, errors, host);
    }

    public bool ValidateSsl(
        object sender,
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        var host = sender is SslStream ssl ? ssl.TargetHostName : null;
        return Validate(certificate, chain, errors, host);
    }

    public bool Validate(
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors errors,
        string? host)
    {
        if (ServerCertificateTrust.IsTrustedByOperatingSystem(errors))
            return true;

        if (ServerCertificateTrust.IsTrustedByExtraRoots(certificate, chain, host))
            return true;

        var receivedCertificate = certificate?.GetRawCertDataString();
        if (CertificatePin.Matches(_trustedCertificate, receivedCertificate))
            return true;

        if (_autodetect && !string.IsNullOrWhiteSpace(receivedCertificate))
        {
            DetectedCertificate = receivedCertificate;
            _log?.Invoke("Server certificate was received and filled in the UI. Verify it out-of-band and click Save if trusted.");
        }

        return false;
    }

    public void ApplyDetected(Action<string> setTrustedCertificate)
    {
        if (string.IsNullOrWhiteSpace(DetectedCertificate))
            return;

        setTrustedCertificate(DetectedCertificate);
    }
}
