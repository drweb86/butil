using BUtil.Core;
using BUtil.Core.FileSystem;

namespace BUtil.Tests.FileSystem;

[TestClass]
public class TempFolderTests
{
    [TestMethod]
    public void Constructor_CreatesUniqueDirectoryAndDisposeDeletesIt()
    {
        string folder;
        using (var tempFolder = new TempFolder())
        {
            folder = tempFolder.Folder;
            Assert.IsTrue(Directory.Exists(folder));
            Assert.IsFalse(folder.EndsWith(".tmp.Folder", StringComparison.OrdinalIgnoreCase));
        }

        Assert.IsFalse(Directory.Exists(folder));
    }

    [TestMethod]
    public void Constructor_WithBaseFolder_CreatesDirectoryInsideBaseFolder()
    {
        var baseFolder = Path.Combine(Path.GetTempPath(), "butil-tempfolder-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(baseFolder);

        try
        {
            string folder;
            using (var tempFolder = new TempFolder(baseFolder))
            {
                folder = tempFolder.Folder;
                Assert.IsTrue(Directory.Exists(folder));
                Assert.AreEqual(
                    Path.GetFullPath(baseFolder).TrimEnd(Path.DirectorySeparatorChar),
                    Path.GetFullPath(Path.GetDirectoryName(folder)!).TrimEnd(Path.DirectorySeparatorChar));
            }

            Assert.IsFalse(Directory.Exists(folder));
        }
        finally
        {
            if (Directory.Exists(baseFolder))
                Directory.Delete(baseFolder, true);
        }
    }

    [TestMethod]
    public void Constructor_CreatesDifferentDirectories()
    {
        using var first = new TempFolder();
        using var second = new TempFolder();

        Assert.AreNotEqual(first.Folder, second.Folder);
        Assert.IsTrue(Directory.Exists(first.Folder));
        Assert.IsTrue(Directory.Exists(second.Folder));
    }

    [TestMethod]
    public void Constructor_OnUnix_CreatesOwnerOnlyDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Unix file modes are not available on Windows.");
            return;
        }

        using var tempFolder = new TempFolder();
        Assert.AreEqual(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(tempFolder.Folder));
    }

    [TestMethod]
    public void WriteAllTextOwnerOnly_CreatesNewFileWithContent()
    {
        using var tempFolder = new TempFolder();
        var path = Path.Combine(tempFolder.Folder, "secret.txt");

        var permissions = PlatformSpecificExperience.Instance.FilePermissionsService;
        permissions.WriteAllTextOwnerOnly(path, "plaintext");

        Assert.AreEqual("plaintext", File.ReadAllText(path));
        _ = Assert.ThrowsExactly<IOException>(() => permissions.WriteAllTextOwnerOnly(path, "again"));

        if (!OperatingSystem.IsWindows())
        {
            Assert.AreEqual(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(path));
        }
    }
}
