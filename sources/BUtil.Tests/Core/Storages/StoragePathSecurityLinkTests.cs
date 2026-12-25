using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.Logs;
using BUtil.Core.Storages;
using System.Diagnostics;
using System.Security;

namespace BUtil.Tests.Core.Storages;

[TestClass]
[DoNotParallelize]
public class StoragePathSecurityLinkTests
{
    [TestMethod]
    public void StoragePathSecurity_RejectsDotWhenEmptyIsNotAllowed()
    {
        var root = CreateTempRoot();
        try
        {
            _ = ExpectThrows<SecurityException>(() =>
                StoragePathSecurity.ResolveRelativePathInsideRoot(root, ".", allowEmpty: false, nameof(root)));
            _ = ExpectThrows<SecurityException>(() =>
                StoragePathSecurity.ResolveRelativePathInsideRoot(root, "./", allowEmpty: false, nameof(root)));
            var resolved = StoragePathSecurity.ResolveRelativePathInsideRoot(root, ".", allowEmpty: true, nameof(root));
            Assert.AreEqual(Path.GetFullPath(root), resolved);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [TestMethod]
    public void StoragePathSecurity_RejectsWindowsAdsAndDeviceNames()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows path names are required.");
            return;
        }

        var root = CreateTempRoot();
        try
        {
            _ = ExpectThrows<SecurityException>(() =>
                StoragePathSecurity.ResolveRelativePathInsideRoot(root, "normal.txt:hidden", allowEmpty: false, nameof(root)));
            _ = ExpectThrows<SecurityException>(() =>
                StoragePathSecurity.ResolveRelativePathInsideRoot(root, "CON", allowEmpty: false, nameof(root)));
            _ = ExpectThrows<SecurityException>(() =>
                StoragePathSecurity.ResolveRelativePathInsideRoot(root, "NUL.txt", allowEmpty: false, nameof(root)));
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [TestMethod]
    public void StoragePathSecurity_RejectsDirectoryLinkOutsideRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        _ = ExpectThrows<SecurityException>(() =>
            StoragePathSecurity.ResolveRelativePathInsideRoot(tree.Root, "to-outside", allowEmpty: true, nameof(tree.Root)));
        _ = ExpectThrows<SecurityException>(() =>
            StoragePathSecurity.ResolveRelativePathInsideRoot(tree.Root, Path.Combine("to-outside", "secret.txt"), allowEmpty: false, nameof(tree.Root)));
        Assert.IsTrue(File.Exists(tree.OutsideSecret));
    }

    [TestMethod]
    public void StoragePathSecurity_AllowsRootThatIsADirectoryLink()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        var resolved = StoragePathSecurity.ResolveRelativePathInsideRoot(tree.DirectoryLink, "secret.txt", allowEmpty: false, nameof(tree.DirectoryLink));
        Assert.AreEqual(Path.GetFullPath(Path.Combine(tree.DirectoryLink, "secret.txt")), resolved);
    }

    [TestMethod]
    public void FolderStorage_Upload_DoesNotFollowDirectoryLinkOutsideRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        var sourceFile = Path.Combine(tree.Root, "payload.txt");
        File.WriteAllText(sourceFile, "PAYLOAD");

        using var storage = new FolderStorage(new MemoryLog(), new FolderStorageSettingsV2
        {
            DestinationFolder = tree.Root,
        });

        _ = ExpectThrows<SecurityException>(() =>
            storage.Upload(sourceFile, Path.Combine("to-outside", "pwned.txt")));
        Assert.IsFalse(File.Exists(Path.Combine(tree.Outside, "pwned.txt")));
        Assert.AreEqual("SECRET-OUTSIDE", File.ReadAllText(tree.OutsideSecret));
    }

    [TestMethod]
    public void FolderStorage_DownloadDeleteAndList_DoNotFollowDirectoryLinkOutsideRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        using var storage = new FolderStorage(new MemoryLog(), new FolderStorageSettingsV2
        {
            DestinationFolder = tree.Root,
        });

        var downloadTarget = Path.Combine(tree.Root, "downloaded.txt");
        _ = ExpectThrows<SecurityException>(() =>
            storage.Download(Path.Combine("to-outside", "secret.txt"), downloadTarget));
        _ = ExpectThrows<SecurityException>(() =>
            storage.Delete(Path.Combine("to-outside", "secret.txt")));
        _ = ExpectThrows<SecurityException>(() =>
            storage.GetFiles("to-outside", SearchOption.AllDirectories));
        _ = ExpectThrows<SecurityException>(() =>
            storage.DeleteFolder("to-outside"));

        Assert.IsFalse(File.Exists(downloadTarget));
        Assert.IsTrue(File.Exists(tree.OutsideSecret));
        Assert.AreEqual("SECRET-OUTSIDE", File.ReadAllText(tree.OutsideSecret));
    }

    [TestMethod]
    public void FolderStorage_Upload_WritesThroughRootDirectoryLink()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        var sourceFile = Path.Combine(tree.Root, "payload.txt");
        File.WriteAllText(sourceFile, "PAYLOAD");

        using var storage = new FolderStorage(new MemoryLog(), new FolderStorageSettingsV2
        {
            DestinationFolder = tree.DirectoryLink,
        });

        storage.Upload(sourceFile, "copied.txt");
        Assert.AreEqual("PAYLOAD", File.ReadAllText(Path.Combine(tree.Outside, "copied.txt")));
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "butil-tests-root-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteRoot(string root)
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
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

    private sealed class LinkTree : IDisposable
    {
        public required string Root { get; init; }
        public required string Outside { get; init; }
        public required string OutsideSecret { get; init; }
        public required string DirectoryLink { get; init; }
        public bool DirectoryLinkCreated { get; init; }

        public static LinkTree Create()
        {
            var root = Path.Combine(Path.GetTempPath(), "butil-path-link-tests-" + Guid.NewGuid().ToString("N"));
            var outside = Path.Combine(Path.GetTempPath(), "butil-path-link-outside-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(root, "inside.txt"), "inside-data");
            var outsideSecret = Path.Combine(outside, "secret.txt");
            File.WriteAllText(outsideSecret, "SECRET-OUTSIDE");

            var directoryLink = Path.Combine(root, "to-outside");
            var directoryLinkCreated = TryCreateDirectoryLink(directoryLink, outside);

            return new LinkTree
            {
                Root = root,
                Outside = outside,
                OutsideSecret = outsideSecret,
                DirectoryLink = directoryLink,
                DirectoryLinkCreated = directoryLinkCreated,
            };
        }

        public void Dispose()
        {
            TryDeleteLink(DirectoryLink);
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
            if (Directory.Exists(Outside))
                Directory.Delete(Outside, true);
        }

        private static bool TryCreateDirectoryLink(string link, string target)
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    var start = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c mklink /J \"{link}\" \"{target}\"",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                    };
                    using var process = Process.Start(start);
                    if (process == null)
                        return false;
                    process.WaitForExit();
                    return process.ExitCode == 0 && Directory.Exists(link);
                }

                Directory.CreateSymbolicLink(link, target);
                return Directory.Exists(link);
            }
            catch
            {
                return false;
            }
        }

        private static void TryDeleteLink(string link)
        {
            try
            {
                if (Directory.Exists(link))
                    Directory.Delete(link);
            }
            catch
            {
                // Best effort before the tree is removed.
            }
        }
    }
}
