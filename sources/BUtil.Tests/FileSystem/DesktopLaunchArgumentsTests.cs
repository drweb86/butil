using BUtil.Core.FileSystem;
using BUtil.Core.Misc;

namespace BUtil.Tests.FileSystem;

[TestClass]
public class DesktopLaunchArgumentsTests
{
    [TestMethod]
    [DataRow("Task=Photos")]
    [DataRow("task=Photos")]
    public void TryGetLaunchTaskName_AcceptsTaskEqualsPrefix(string taskArgument)
    {
        var parsed = DesktopLaunchArguments.TryGetLaunchTaskName(["LaunchTask", taskArgument], out var taskName);

        Assert.IsTrue(parsed);
        Assert.AreEqual("Photos", taskName);
    }

    [TestMethod]
    [DataRow("Task")]
    [DataRow("TaskPhotos")]
    [DataRow("Run=Photos")]
    public void TryGetLaunchTaskName_RejectsMissingEquals(string taskArgument)
    {
        var parsed = DesktopLaunchArguments.TryGetLaunchTaskName(["LaunchTask", taskArgument], out var taskName);

        Assert.IsFalse(parsed);
        Assert.IsNull(taskName);
    }

    [TestMethod]
    public void TryGetRestoreStorageFolder_CanonicalizesParentSegments()
    {
        var root = Path.Combine(Path.GetTempPath(), "butil-restore-launch-" + Guid.NewGuid().ToString("N"));
        var storage = Path.Combine(root, "backup");
        var nested = Path.Combine(storage, "nested");
        Directory.CreateDirectory(nested);
        var stateFile = Path.Combine(nested, "..", IncrementalBackupModelConstants.BrotliAes256V1StateFile);

        try
        {
            var parsed = RestoreLaunchArguments.TryGetRestoreStorageFolder([stateFile], out var folder);

            Assert.IsTrue(parsed);
            Assert.AreEqual(
                Path.GetFullPath(storage).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                folder!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            Assert.IsTrue(Path.IsPathFullyQualified(folder));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestMethod]
    public void TryGetRestoreStorageFolder_ResolvesBareFileNameAgainstCurrentDirectory()
    {
        var parsed = RestoreLaunchArguments.TryGetRestoreStorageFolder(
            [IncrementalBackupModelConstants.BrotliAes256V1StateFile],
            out var folder);

        Assert.IsTrue(parsed);
        Assert.AreEqual(
            Path.GetFullPath(Environment.CurrentDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            folder!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    }
}
