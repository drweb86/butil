using BUtil.Core.FileSystem;
using BUtil.Core.Logs;
using BUtil.Core.Storages;
using BUtil.Storages.AzureBlob;
using BUtil.Storages.Ftps;
using BUtil.Storages.S3;
using System.Security;

namespace BUtil.Tests.Core.Storages;

[TestClass]
public class RemotePathHardeningTests
{
    [TestMethod]
    public void RemotePaths_NormalizesSafeRelativeNames()
    {
        Assert.AreEqual("backups/my-pc", RemotePaths.NormalizeRelative(@"backups\.\my-pc"));
        Assert.AreEqual(string.Empty, RemotePaths.NormalizeRelative("", allowEmpty: true));
        Assert.IsTrue(RemotePaths.IsValidRelative("folder/file.txt"));
    }

    [TestMethod]
    [DataRow("backups/../other")]
    [DataRow("..")]
    [DataRow("/data/secret")]
    [DataRow("C:/Users/secret.txt")]
    [DataRow("folder/file:name")]
    [DataRow("folder/\nfile.txt")]
    [DataRow("folder/\r\nfile.txt")]
    public void RemotePaths_RejectsUnsafeRelativeNames(string path)
    {
        Assert.IsFalse(RemotePaths.IsValidRelative(path));
        _ = ExpectThrows<SecurityException>(() => RemotePaths.NormalizeRelative(path));
    }

    [TestMethod]
    public void LinuxFileHelper_RejectsControlCharacters()
    {
        _ = ExpectThrows<SecurityException>(() => LinuxFileHelper.NormalizeNotNullablePath("folder/\nfile.txt"));
        _ = ExpectThrows<SecurityException>(() => LinuxFileHelper.NormalizeNotNullablePath("folder/\rfile.txt"));
        Assert.AreEqual("folder/file.txt", LinuxFileHelper.NormalizeNotNullablePath("/folder/file.txt/"));
    }

    [TestMethod]
    public void FtpsCertificatePin_MatchesHexCaseInsensitively()
    {
        Assert.IsTrue(FtpsCertificatePin.Matches("aabbcc", "AABBCC"));
        Assert.IsTrue(FtpsCertificatePin.Matches("AABBCC", "aabbcc"));
        Assert.IsFalse(FtpsCertificatePin.Matches("aabbcc", "aabbcd"));
        Assert.IsFalse(FtpsCertificatePin.Matches("not-hex", "aabbcc"));
        Assert.IsFalse(FtpsCertificatePin.Matches("", "aabbcc"));
    }

    [TestMethod]
    [DataRow("backups")]
    [DataRow("butil-backups")]
    [DataRow("abc")]
    public void AzureContainerName_AcceptsValidNames(string containerName)
    {
        Assert.IsTrue(AzureBlobStorage.IsValidContainerName(containerName));
    }

    [TestMethod]
    [DataRow("ab")]
    [DataRow("Backups")]
    [DataRow("bad_name")]
    [DataRow("-backups")]
    [DataRow("backups-")]
    [DataRow("back--ups")]
    [DataRow("back/ups")]
    [DataRow("back\nups")]
    public void AzureContainerName_RejectsInvalidNames(string containerName)
    {
        Assert.IsFalse(AzureBlobStorage.IsValidContainerName(containerName));
    }

    [TestMethod]
    public void AzureBlobStorage_RejectsUnsafePathPrefix()
    {
        _ = ExpectThrows<SecurityException>(() =>
        {
            using var storage = new AzureBlobStorage(new MemoryLog(), AzureSettings("backups/../other"));
        });
    }

    [TestMethod]
    public void S3Storage_RejectsUnsafePathPrefix()
    {
        _ = ExpectThrows<SecurityException>(() =>
        {
            using var storage = new S3Storage(new MemoryLog(), S3Settings("backups/../other"));
        });
    }

    private static AzureBlobStorageSettingsV2 AzureSettings(string pathPrefix) => new()
    {
        AccountName = "mystorageacct",
        AccountKey = Convert.ToBase64String(new byte[64]),
        ContainerName = "backups",
        PathPrefix = pathPrefix,
    };

    private static S3StorageSettingsV2 S3Settings(string pathPrefix) => new()
    {
        Provider = "Custom",
        AccessKey = "access-key",
        SecretKey = "secret-key",
        BucketName = "my-backup-bucket",
        ServiceUrl = "https://s3.example.com",
        PathPrefix = pathPrefix,
    };

    private static TException ExpectThrows<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            Assert.Fail("Exception expected.");
        }
        catch (TException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("Exception expected.");
    }
}
