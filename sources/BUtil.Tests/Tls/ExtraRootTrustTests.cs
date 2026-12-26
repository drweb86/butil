using BUtil.Tls;
using System.Net;
using System.Net.Http;
using System.Net.Security;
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
    public void BundledChinaRoots_HaveExpectedFingerprints()
    {
        var china = ExtraRootCertificates.ForRegion("china");
        Assert.AreEqual(23, china.Count);

        CollectionAssert.AreEquivalent(
            new[]
            {
                "8A71DE6559336F426C26E53880D00D88A18DA4C6A91F0DCB6194E206C5C96387",
                "30FBBA2C32238E2A98547AF97931E550428B9B3F1C8EEB6633DCFA86C5B27DD3",
                "F3896F88FE7C0A882766A7FA6AD2749FB57A7F3E98FB769C1FA7B09C2C44D5AE",
                "574DF6931E278039667B720AFDC1600FC27EB66DD3092979FB73856487212882",
                "E0D3226AEB1163C2E48FF9BE3B50B4C6431BE7BB1EACC5C36B5D5EC509039A08",
                "BE4B56CB5056C0136A526DF444508DAA36A0B54F42E4AC38F72AF470E479654C",
                "06C08D7DAFD876971EB1124FE67F847EC0C7A158D3EA53CBE940E2EA9791F4C3",
                "C0076B9EF0531FB1A656D67C4EBE97CD5DBAA41EF44598ACC2489878C92D8711",
                "FF112D2CFCF312D74616939F92DC6CE6E5125C4FC6AB8E7134C3B8DADABDBACD",
                "D03F82E2DCFB65F883D9B549BD57989656A127246C1582979CE6BCB1F9AA1181",
                "7DA12702A4B019EBB1EEDCB1F06D09D641722DE7C2018E481766543AD62E580D",
                "1EC27345101A4D5F8EB4BD0828C73A589BB68E069DEF02841ED943C1E68B4A18",
                "2A3CAC9C7DE4019C43546C73FB5B00B7FDA1B92ADC8D85BA43E6A34898EB00D6",
                "5FC09A7DB2B91E876CBEA87060A9FEDF0291698150977853BC4B5AA654989FBD",
                "AA486528A63D0017D2C7077B567FC2875B4BB266783CD8A58B726F9AC297201F",
                "307C77562B1532AE5FA6E63ED597CD54A0CBCC111F3598A7CCB2E19DD1351362",
                "6A19BCC7FAD2A5664F779BF143A72A2B079AC476E56FACBA48C352635CB4718F",
                "B57F25B3469D18984D8B77C1534AF005B884D7BFF6D56E95D538815966908004",
                "8ECEA3AEF6B76A2A96D22F558806224C7BDDA6C0F5163BBA91488DF0A1ECB4F8",
                "8C18BBBA690D957DE6A56AE919335F443431C1D58A8634B336EE239D381AC933",
                "837DA2D7BC4C963F760B5F9C3020A5A6DEA072D866BDB9F7AE68B2B89EF37DF2",
                "6A92AA802C87B9852F6BA11A3F912B4B02465E202AA388FEAD7E517DC7CA0227",
                "305AE8BFDE2FA59DBA25243E10C82237AA50516099F32579308E32C02CE10536",
            },
            china.Select(certificate => certificate.GetCertHashString(HashAlgorithmName.SHA256)).ToArray());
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
    public void ExtraRootHttp_AcceptsOperatingSystemTrust()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://nas.example.com/");
        Assert.IsTrue(ExtraRootHttp.Validate(request, certificate: null, chain: null, SslPolicyErrors.None));
    }

    [TestMethod]
    public void ExtraRootHttp_RejectsUntrustedCertificate()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var leaf = CreateLeaf(authority, "nas.example.com");
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://nas.example.com/");

        Assert.IsFalse(ExtraRootHttp.Validate(request, leaf, chain: null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [TestMethod]
    public void CertificatePin_MatchesHexCaseInsensitively()
    {
        Assert.IsTrue(CertificatePin.Matches("aabbcc", "AABBCC"));
        Assert.IsFalse(CertificatePin.Matches("aabbcc", "aabbcd"));
        Assert.IsFalse(CertificatePin.Matches("not-hex", "aabbcc"));
        Assert.IsFalse(CertificatePin.Matches("", "aabbcc"));
    }

    [TestMethod]
    public void HttpCertificateTrust_AcceptsPinnedLeafWithoutHostnameMatch()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var leaf = CreateLeaf(authority, "nas.example.com");
        var trust = new HttpCertificateTrust(leaf.GetRawCertDataString(), autodetect: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://other.example.com/");

        Assert.IsTrue(trust.ValidateHttp(request, leaf, chain: null, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.IsNull(trust.DetectedCertificate);
    }

    [TestMethod]
    public void HttpCertificateTrust_AutodetectRemembersLeafAndRejects()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var leaf = CreateLeaf(authority, "nas.example.com");
        var trust = new HttpCertificateTrust(trustedCertificate: null, autodetect: true);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://nas.example.com/");

        Assert.IsFalse(trust.ValidateHttp(request, leaf, chain: null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.AreEqual(leaf.GetRawCertDataString(), trust.DetectedCertificate);

        var applied = string.Empty;
        trust.ApplyDetected(hex => applied = hex);
        Assert.AreEqual(leaf.GetRawCertDataString(), applied);
    }

    [TestMethod]
    public void HttpCertificateTrust_RejectsUntrustedCertificateWithoutPin()
    {
        using var authority = CreateAuthority("BUtil Extra Root");
        using var leaf = CreateLeaf(authority, "nas.example.com");
        var trust = new HttpCertificateTrust(trustedCertificate: "AABBCC", autodetect: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://nas.example.com/");

        Assert.IsFalse(trust.ValidateHttp(request, leaf, chain: null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.IsNull(trust.DetectedCertificate);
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
