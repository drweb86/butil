using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tls;

/// <summary>
/// Shared TLS server-certificate checks. Operating-system trust stays with the
/// platform stack. This type adds the bundled extra roots so any transport can
/// reuse the same validation later.
/// </summary>
public static class ServerCertificateTrust
{
    public static bool IsTrustedByOperatingSystem(SslPolicyErrors policyErrors) =>
        policyErrors == SslPolicyErrors.None;

    public static bool IsTrustedByExtraRoots(X509Certificate? certificate, X509Chain? presentedChain, string? host) =>
        IsTrustedByRoots(certificate, presentedChain, host, ExtraRootCertificates.All);

    internal static bool IsTrustedByRoots(
        X509Certificate? certificate,
        X509Chain? presentedChain,
        string? host,
        IReadOnlyList<X509Certificate2> roots)
    {
        if (certificate == null || string.IsNullOrWhiteSpace(host) || roots.Count == 0)
            return false;

        var owned = certificate as X509Certificate2 ?? X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        try
        {
            if (!CertificateHostMatch.Matches(owned, host))
                return false;

            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            foreach (var root in roots)
                chain.ChainPolicy.CustomTrustStore.Add(root);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
            chain.ChainPolicy.DisableCertificateDownloads = false;

            if (presentedChain != null)
            {
                foreach (var element in presentedChain.ChainElements)
                    chain.ChainPolicy.ExtraStore.Add(element.Certificate);
                chain.ChainPolicy.ExtraStore.AddRange(presentedChain.ChainPolicy.ExtraStore);
            }

            return chain.Build(owned);
        }
        finally
        {
            if (!ReferenceEquals(owned, certificate))
                owned.Dispose();
        }
    }
}
