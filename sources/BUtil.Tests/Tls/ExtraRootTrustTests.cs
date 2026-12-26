using BUtil.Tls;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tests.Tls;

[TestClass]
public class ExtraRootTrustTests
{
    [TestMethod]
    public void BundledRussiaRoots_HaveExpectedFingerprints()
    {
        var russia = ExtraRootCertificates.ForRegion("russia");
        Assert.AreEqual(4, russia.Count);

        CollectionAssert.AreEquivalent(
            new[]
            {
                "D26D2D0231B7C39F92CC738512BA54103519E4405D68B5BD703E9788CA8ECF31",
                "5B51DB721B7C34958ED7432AE917A91297DD37508B2CAE4F858FFBAC6BC525EF",
                "0A3C804ACF2E70223E222D6599EB788DCCA3EECCF7F2667CB371C178AD07DB51",
                "664B2C6F7702EBF332098788BCFF73044EA839BC450648164FC48D7CF2564A9E",
            },
            russia.Select(certificate => certificate.GetCertHashString(HashAlgorithmName.SHA256)).ToArray());
    }

    [TestMethod]
    public void ExtraRoots_CanBeUsedAsCustomTrustStore()
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        foreach (var root in ExtraRootCertificates.All)
            chain.ChainPolicy.CustomTrustStore.Add(root);
        Assert.AreEqual(ExtraRootCertificates.All.Count, chain.ChainPolicy.CustomTrustStore.Count);
    }

    [TestMethod]
    public void ExtraRoots_AcceptChainForMatchingHost()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var leaf = CreateLeaf(authority, "nas.example.com");

        Assert.IsTrue(ServerCertificateTrust.IsTrustedByRoots(leaf, presentedChain: null, "nas.example.com", [authority]));
        Assert.IsFalse(ServerCertificateTrust.IsTrustedByExtraRoots(leaf, presentedChain: null, "nas.example.com"));
    }

    [TestMethod]
    public void ExtraRoots_RejectChainWhenHostDoesNotMatch()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var leaf = CreateLeaf(authority, "nas.example.com");

        Assert.IsFalse(ServerCertificateTrust.IsTrustedByRoots(leaf, presentedChain: null, "other.example.com", [authority]));
    }

    [TestMethod]
    public void HostMatch_AcceptsWildcardAndIpNames()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var wildcard = CreateLeaf(authority, "*.example.com");
        using var ip = CreateLeaf(authority, "192.168.1.10");

        Assert.IsTrue(CertificateHostMatch.Matches(wildcard, "nas.example.com"));
        Assert.IsFalse(CertificateHostMatch.Matches(wildcard, "example.com"));
        Assert.IsFalse(CertificateHostMatch.Matches(wildcard, "a.b.example.com"));
        Assert.IsTrue(CertificateHostMatch.Matches(ip, "192.168.1.10"));
        Assert.IsFalse(CertificateHostMatch.Matches(ip, "192.168.1.11"));
    }

    private static X509Certificate2 CreateAuthority(string commonName)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={commonName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    private static X509Certificate2 CreateLeaf(X509Certificate2 authority, string host)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={host}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], true));

        var san = new SubjectAlternativeNameBuilder();
        if (IPAddress.TryParse(host, out var address))
            san.AddIpAddress(address);
        else
            san.AddDnsName(host);
        request.CertificateExtensions.Add(san.Build());

        var serial = RandomNumberGenerator.GetBytes(8);
        using var issued = request.Create(authority, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(7), serial);
        return issued.CopyWithPrivateKey(key);
    }
}
