using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.FileSystem;
using BUtil.Core.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Core.Storages;
using BUtil.Interop.Tasks;
using System.Security;

namespace BUtil.Tests.Core;

[TestClass]
public class PathContainmentTests
{
    [TestMethod]
    public void GetRelativeFileName_ReturnsPathUnderFolder()
    {
        var relative = FileHelper.GetRelativeFileName(@"C:\backup\docs", @"C:\backup\docs\notes\a.txt");
        Assert.AreEqual(@"notes\a.txt", relative);
    }

    [TestMethod]
    public void GetRelativeFileName_RejectsAbsoluteRemainder()
    {
        _ = ExpectThrows<SecurityException>(() =>
            FileHelper.GetRelativeFileName("X", @"X\C:\Users\victim\Startup\payload.exe"));
    }

    [TestMethod]
    public void GetRelativeFileName_RejectsParentSegments()
    {
        _ = ExpectThrows<SecurityException>(() =>
            FileHelper.GetRelativeFileName("X", @"X\..\..\evil.txt"));
        _ = ExpectThrows<SecurityException>(() =>
            FileHelper.GetRelativeFileName(@"C:\backup\docs", @"C:\backup\docs\..\..\evil.txt"));
    }

    [TestMethod]
    public void GetRelativeFileName_RejectsNameOutsideFolder()
    {
        _ = ExpectThrows<SecurityException>(() =>
            FileHelper.GetRelativeFileName(@"C:\backup\docs", @"C:\Windows\evil.txt"));
    }

    [TestMethod]
    public void RestoreDownload_DoesNotWriteOutsideDestination()
    {
        var destination = Path.Combine(Path.GetTempPath(), "butil-restore-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "butil-outside-" + Guid.NewGuid().ToString("N") + ".txt");
        Directory.CreateDirectory(destination);

        try
        {
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            using var services = new StorageSpecificServicesIoc(common, new FolderStorageSettingsV2
            {
                DestinationFolder = destination,
            });

            var sourceItem = new SourceItemV2("X", true);
            var storageFile = new StorageFile
            {
                FileState = new FileState
                {
                    FileName = "X\\" + outside,
                    Size = 0,
                    Sha512 = string.Empty,
                },
                StorageRelativeFileName = "missing.aes256v1",
                StorageMethod = "Encrypted AES256",
                StoragePassword = "pw",
            };

            _ = ExpectThrows<SecurityException>(() =>
                services.ApplicationStorageService.Download(sourceItem, storageFile, destination));
            Assert.IsFalse(File.Exists(outside));
            Assert.AreEqual(0, Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Length);
        }
        finally
        {
            if (File.Exists(outside))
                File.Delete(outside);
            if (Directory.Exists(destination))
                Directory.Delete(destination, true);
        }
    }

    [TestMethod]
    public void RestoreDownload_RejectsParentTraversal()
    {
        var destination = Path.Combine(Path.GetTempPath(), "butil-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);

        try
        {
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            using var services = new StorageSpecificServicesIoc(common, new FolderStorageSettingsV2
            {
                DestinationFolder = destination,
            });

            var sourceItem = new SourceItemV2(@"C:\backup\docs", true);
            var storageFile = new StorageFile
            {
                FileState = new FileState
                {
                    FileName = @"C:\backup\docs\..\..\evil.txt",
                    Size = 0,
                    Sha512 = string.Empty,
                },
            };

            _ = ExpectThrows<SecurityException>(() =>
                services.ApplicationStorageService.Download(sourceItem, storageFile, destination));
        }
        finally
        {
            if (Directory.Exists(destination))
                Directory.Delete(destination, true);
        }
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
