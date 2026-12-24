using BUtil.Core.Logs;
using BUtil.Storages.WebDav;
using System.Security;

namespace BUtil.Tests.Core.Storages;

[TestClass]
public class WebDavPathSecurityTests
{
    [TestMethod]
    public void GetUri_KeepsSafePathsUnderBasePath()
    {
        using var storage = CreateStorage("/remote.php/dav/files/user/Backups");

        Assert.AreEqual(
            "/remote.php/dav/files/user/Backups/folder/file%20name.txt",
            storage.GetUri("folder/file name.txt"));
        Assert.AreEqual(
            "/remote.php/dav/files/user/Backups/",
            storage.GetUri(null));
    }

    [TestMethod]
    public void GetUri_RejectsParentAndCurrentSegments()
    {
        using var storage = CreateStorage("/Backups");

        _ = ExpectThrows<SecurityException>(() => storage.GetUri("../secret.txt"));
        _ = ExpectThrows<SecurityException>(() => storage.GetUri("folder/../../secret.txt"));
        _ = ExpectThrows<SecurityException>(() => storage.GetUri("folder/./file.txt"));
        _ = ExpectThrows<SecurityException>(() => storage.GetUri("..\\secret.txt"));
    }

    [TestMethod]
    public void GetUri_RejectsAbsoluteDriveAndControlCharacterPaths()
    {
        using var storage = CreateStorage("/Backups");

        _ = ExpectThrows<SecurityException>(() => storage.GetUri("C:/Windows/secret.txt"));
        _ = ExpectThrows<SecurityException>(() => storage.GetUri("folder/\u0001file.txt"));
    }

    [TestMethod]
    public void GetUri_ResolvedRequestStaysUnderBasePath()
    {
        using var storage = CreateStorage("/remote.php/dav/files/user/Backups");
        var resolved = new Uri(new Uri("https://example.com"), storage.GetUri("folder/file.txt"));

        Assert.AreEqual("/remote.php/dav/files/user/Backups/folder/file.txt", resolved.AbsolutePath);
        Assert.IsTrue(resolved.AbsolutePath.StartsWith("/remote.php/dav/files/user/Backups/", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TryToRelativePath_AcceptsHrefUnderBasePath()
    {
        using var storage = CreateStorage("/remote.php/dav/files/user/Backups");

        Assert.IsTrue(storage.TryToRelativePath(
            "/remote.php/dav/files/user/Backups/folder/file.txt",
            out var relative));
        Assert.AreEqual("folder/file.txt", relative);

        Assert.IsTrue(storage.TryToRelativePath(
            "https://example.com/remote.php/dav/files/user/Backups/folder/file%20name.txt",
            out relative));
        Assert.AreEqual("folder/file name.txt", relative);
    }

    [TestMethod]
    public void TryToRelativePath_RejectsTraversalAndEncodedDots()
    {
        using var storage = CreateStorage("/remote.php/dav/files/user/Backups");

        Assert.IsFalse(storage.TryToRelativePath(
            "/remote.php/dav/files/user/Backups/../../Documents/secret.docx",
            out _));
        Assert.IsFalse(storage.TryToRelativePath(
            "/remote.php/dav/files/user/Backups/%2e%2e/%2e%2e/Documents/secret.docx",
            out _));
        Assert.IsFalse(storage.TryToRelativePath(
            "https://example.com/remote.php/dav/files/user/Backups/%2e%2e/Documents/secret.docx",
            out _));
        Assert.IsFalse(storage.TryToRelativePath(
            "https://example.com/remote.php/dav/files/user/Backups/%2e%2e%2fDocuments/secret.docx",
            out _));
    }

    [TestMethod]
    public void TryToRelativePath_RejectsHrefOutsideBasePrefix()
    {
        using var storage = CreateStorage("/remote.php/dav/files/user/Backups");

        Assert.IsFalse(storage.TryToRelativePath(
            "/remote.php/dav/files/user/Documents/secret.docx",
            out _));
        Assert.IsFalse(storage.TryToRelativePath(
            "/remote.php/dav/files/user/BackupsExtra/file.txt",
            out _));
        Assert.IsFalse(storage.TryToRelativePath(
            "https://example.com/remote.php/dav/files/Documents/secret.docx",
            out _));
    }

    [TestMethod]
    public void TryToRelativePath_AllowsRootBasePathWithoutEscaping()
    {
        using var storage = CreateStorage(string.Empty);

        Assert.IsTrue(storage.TryToRelativePath("/folder/file.txt", out var relative));
        Assert.AreEqual("folder/file.txt", relative);
        Assert.IsFalse(storage.TryToRelativePath("/../../etc/passwd", out _));
        Assert.AreEqual("/folder/file.txt", storage.GetUri("folder/file.txt"));
    }

    private static WebDavStorage CreateStorage(string basePath)
    {
        return new WebDavStorage(new MemoryLog(), new WebDavStorageSettingsV2
        {
            Host = "example.com",
            User = "user",
            Password = "password",
            BasePath = basePath,
            UseHttps = true,
        });
    }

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
