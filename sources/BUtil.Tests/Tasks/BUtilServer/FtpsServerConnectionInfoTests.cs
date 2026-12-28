using BUtil.Core.TasksTree.BUtilServer.Server;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace BUtil.Tests.Tasks.BUtilServer;

[TestClass]
public class FtpsServerConnectionInfoTests
{
    [TestMethod]
    public void CollectHostValues_SkipsLoopbackAndKeepsHostName()
    {
        var hosts = ConnectionDetailsText.CollectHostValues("butil-test-host", "0.0.0.0");

        Assert.IsFalse(hosts.Any(host => IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)));
        Assert.IsTrue(hosts.Contains("butil-test-host"));
    }

    [TestMethod]
    public void FormatFingerprint_UsesColonSeparatedUppercaseHex()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=BUtil FTPS Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        var sha256 = ConnectionDetailsText.FormatFingerprint(certificate, HashAlgorithmName.SHA256);
        var expected = certificate.GetCertHashString(HashAlgorithmName.SHA256).ToUpperInvariant();

        Assert.AreEqual(expected.Length / 2 * 3 - 1, sha256.Length);
        Assert.AreEqual(sha256, sha256.ToUpperInvariant());
        StringAssert.Contains(sha256, ":");
    }

    [TestMethod]
    public void Build_IncludesHostsPortPasswordAndFingerprints()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=BUtil FTPS Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var sha256 = ConnectionDetailsText.FormatFingerprint(certificate, HashAlgorithmName.SHA256);
        var sha1 = ConnectionDetailsText.FormatFingerprint(certificate, HashAlgorithmName.SHA1);

        var text = ConnectionDetailsText.Build(new ConnectionDetailsInput
        {
            Hosts = ["192.168.1.5", "butil-test-host"],
            Port = "10999",
            Accounts =
            [
                new ConnectionDetailsAccount
                {
                    Login = "user",
                    Password = "secret-password",
                    Folder = @"C:\share",
                    ReadOnly = false,
                }
            ],
            IsSelfSigned = true,
            Sha256 = sha256,
            Sha1 = sha1,
        });

        StringAssert.Contains(text, "192.168.1.5");
        StringAssert.Contains(text, "10999");
        StringAssert.Contains(text, "secret-password");
        StringAssert.Contains(text, sha256);
        StringAssert.Contains(text, sha1);
    }
}
