using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.FileSystem;
using BUtil.Core.Logs;
using BUtil.Core.Services;
using BUtil.Core.Storages;
using BUtil.Interop.Tasks;
using BUtil.Interop.Tasks.Events;
using BUtil.Tasks.Common.States;
using System.Diagnostics;

namespace BUtil.Tests.FileSystem;

[TestClass]
[DoNotParallelize]
public class LocalFileEnumerationTests
{
    [TestMethod]
    public void EnumerateFiles_SkipsDirectoryLinkOutsideRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        var files = LocalFileEnumeration.EnumerateFiles(tree.Source, SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .ToArray();

        CollectionAssert.AreEquivalent(new[] { "inside.txt" }, files);
        Assert.IsTrue(File.Exists(tree.OutsideSecret));
    }

    [TestMethod]
    public void EnumerateFiles_FollowsLinkWhenItIsTheRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        var files = LocalFileEnumeration.EnumerateFiles(tree.DirectoryLink, SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .ToArray();

        CollectionAssert.AreEquivalent(new[] { "secret.txt" }, files);
    }

    [TestMethod]
    public void EnumerateFiles_DoesNotFollowDirectoryLinkCycle()
    {
        using var tree = LinkTree.Create(createCycle: true);
        if (!tree.CycleLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        var files = LocalFileEnumeration.EnumerateFiles(tree.Source, SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .ToArray();

        CollectionAssert.Contains(files, "inside.txt");
        CollectionAssert.DoesNotContain(files, "secret.txt");
    }

    [TestMethod]
    public void FolderStorage_GetFiles_SkipsDirectoryLinkOutsideRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        using var storage = new FolderStorage(new MemoryLog(), new FolderStorageSettingsV2
        {
            DestinationFolder = tree.Source,
        });

        var files = storage.GetFiles(null, SearchOption.AllDirectories);
        CollectionAssert.AreEquivalent(new[] { "inside.txt" }, files);
        CollectionAssert.DoesNotContain(storage.GetFolders(string.Empty), Path.GetFileName(tree.DirectoryLink));
    }

    [TestMethod]
    public void GetStateOfSourceItemTask_SkipsDirectoryLinkOutsideRoot()
    {
        using var tree = LinkTree.Create();
        if (!tree.DirectoryLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        using var services = new CommonServicesIoc(new MemoryLog(), _ => { });
        var task = new GetStateOfSourceItemTask(
            new TaskEvents(),
            new SourceItemV2(tree.Source, true),
            [],
            services);

        task.Execute();

        Assert.IsTrue(task.IsSuccess);
        var names = task.SourceItemState!.FileStates.Select(x => Path.GetFileName(x.FileName)).ToArray();
        CollectionAssert.AreEquivalent(new[] { "inside.txt" }, names);
        Assert.IsFalse(task.SourceItemState.FileStates.Any(x => File.ReadAllText(x.FileName) == "SECRET-OUTSIDE"));
    }

    [TestMethod]
    public void GetStateOfSourceItemTask_DirectoryLinkCycle_DoesNotThrow()
    {
        using var tree = LinkTree.Create(createCycle: true);
        if (!tree.CycleLinkCreated)
        {
            Assert.Inconclusive("Directory links are not available.");
            return;
        }

        using var services = new CommonServicesIoc(new MemoryLog(), _ => { });
        var task = new GetStateOfSourceItemTask(
            new TaskEvents(),
            new SourceItemV2(tree.Source, true),
            [],
            services);

        task.Execute();

        Assert.IsTrue(task.IsSuccess);
        var names = task.SourceItemState!.FileStates.Select(x => Path.GetFileName(x.FileName)).ToArray();
        CollectionAssert.AreEquivalent(new[] { "inside.txt" }, names);
    }

    private sealed class LinkTree : IDisposable
    {
        public required string Root { get; init; }
        public required string Source { get; init; }
        public required string Outside { get; init; }
        public required string OutsideSecret { get; init; }
        public required string DirectoryLink { get; init; }
        public required string CycleLink { get; init; }
        public bool DirectoryLinkCreated { get; init; }
        public bool CycleLinkCreated { get; init; }

        public static LinkTree Create(bool createCycle = false)
        {
            var root = Path.Combine(Path.GetTempPath(), "butil-link-tests-" + Guid.NewGuid().ToString("N"));
            var source = Path.Combine(root, "source");
            var outside = Path.Combine(root, "outside");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(source, "inside.txt"), "inside-data");
            var outsideSecret = Path.Combine(outside, "secret.txt");
            File.WriteAllText(outsideSecret, "SECRET-OUTSIDE");

            var directoryLink = Path.Combine(source, "to-outside");
            var cycleLink = Path.Combine(source, "loop");
            var directoryLinkCreated = TryCreateDirectoryLink(directoryLink, outside);
            var cycleLinkCreated = createCycle && TryCreateDirectoryLink(cycleLink, source);

            return new LinkTree
            {
                Root = root,
                Source = source,
                Outside = outside,
                OutsideSecret = outsideSecret,
                DirectoryLink = directoryLink,
                CycleLink = cycleLink,
                DirectoryLinkCreated = directoryLinkCreated,
                CycleLinkCreated = cycleLinkCreated,
            };
        }

        public void Dispose()
        {
            TryDeleteLink(DirectoryLink);
            TryDeleteLink(CycleLink);
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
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
