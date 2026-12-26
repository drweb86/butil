using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Core.Storages;
using BUtil.Tasks.Common.Storage;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace BUtil.Tests.Tasks.IncrementalBackup;

[TestClass]
public class StoragePasswordRotationTests
{
    [ModuleInitializer]
    internal static void RegisterFolderStorage()
    {
        StorageProviderRegistry.Register(
            "Folder",
            "Folder",
            new FolderStorageSettingsProvider(),
            typeof(FolderStorageSettingsV2),
            (log, settings, _) => new FolderStorage(log, (FolderStorageSettingsV2)settings));
    }

    [TestMethod]
    public void TryChange_ReencryptsStateAndRewritesVerificationScript()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };
        WriteState(settings, "old-password-value");

        var error = StoragePasswordRotation.TryChange(settings, "old-password-value", "new-password-value");

        Assert.IsNull(error);
        Assert.IsTrue(TryRead(settings, "new-password-value"));
        Assert.IsFalse(TryRead(settings, "old-password-value"));

        var powershellScripts = Directory.GetFiles(dir.Path, "*.ps1");
        var shellScripts = Directory.GetFiles(dir.Path, "*.sh");
        Assert.AreEqual(1, powershellScripts.Length);
        Assert.AreEqual(1, shellScripts.Length);
        var script = File.ReadAllText(powershellScripts[0]);
        var shell = File.ReadAllText(shellScripts[0]);
        var statePath = Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile);
        StringAssert.Contains(script, IncrementalBackupModelConstants.BrotliAes256V2StateFile);
        StringAssert.Contains(script, Sha512(statePath));
        StringAssert.Contains(script, new FileInfo(statePath).Length.ToString());
        StringAssert.Contains(script, "ExecutionPolicy Bypass");
        StringAssert.Contains(shell, IncrementalBackupModelConstants.BrotliAes256V2StateFile);
        StringAssert.Contains(shell, Sha512(statePath));
        StringAssert.Contains(shell, new FileInfo(statePath).Length.ToString());
        StringAssert.Contains(shell, "sha512sum");
    }

    [TestMethod]
    public void TryRead_UpgradesV1StateAndLeavesCompatibilityFile()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };
        WriteLegacyV1State(dir.Path, "old-password-value");

        Assert.IsTrue(TryRead(settings, "old-password-value"));
        Assert.IsTrue(File.Exists(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile)));
        Assert.IsTrue(File.Exists(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V1StateFile)));
        Assert.IsFalse(TryReadCompatibilityAsState(dir.Path, "old-password-value"));
        Assert.IsTrue(TryRead(settings, "old-password-value"));
    }

    [TestMethod]
    public void TryChange_NoState_SucceedsWithoutWriting()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };

        var error = StoragePasswordRotation.TryChange(settings, "old-password-value", "new-password-value");

        Assert.IsNull(error);
        Assert.IsFalse(File.Exists(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V1StateFile)));
        Assert.IsFalse(File.Exists(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile)));
        Assert.IsFalse(StoragePasswordRotation.StateExists(settings));
        Assert.AreEqual(0, Directory.GetFiles(dir.Path, "*.ps1").Length);
        Assert.AreEqual(0, Directory.GetFiles(dir.Path, "*.sh").Length);
    }

    [TestMethod]
    public void TryChange_StorageAlreadyUsesNewPassword_SucceedsWithoutRewriting()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };
        WriteState(settings, "new-password-value");
        var before = File.ReadAllBytes(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile));

        Assert.IsTrue(StoragePasswordRotation.StorageAlreadyUsesPassword(settings, "new-password-value"));
        Assert.IsFalse(StoragePasswordRotation.StorageAlreadyUsesPassword(settings, "old-password-value"));

        var error = StoragePasswordRotation.TryChange(settings, "old-password-value", "new-password-value");

        Assert.IsNull(error);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile)));
        Assert.IsTrue(TryRead(settings, "new-password-value"));
    }

    [TestMethod]
    public void TryChange_WrongOldPassword_LeavesOriginalState()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };
        WriteState(settings, "old-password-value");
        var before = File.ReadAllBytes(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile));

        var error = StoragePasswordRotation.TryChange(settings, "wrong-password", "new-password-value");

        Assert.IsFalse(string.IsNullOrWhiteSpace(error));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V2StateFile)));
        Assert.IsTrue(TryRead(settings, "old-password-value"));
    }

    private static void WriteLegacyV1State(string storage, string password)
    {
        var json = Path.Combine(storage, "legacy.json");
        var brotli = Path.Combine(storage, "legacy.brotli");
        var encrypted = Path.Combine(storage, IncrementalBackupModelConstants.BrotliAes256V1StateFile);
        File.WriteAllText(json, "{}");
        using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
        common.CompressionService.CompressBrotliFile(json, brotli);
        EncryptionServiceV1.EncryptFile(brotli, encrypted, password);
        File.Delete(json);
        File.Delete(brotli);
    }

    private static bool TryReadCompatibilityAsState(string storage, string password)
    {
        var encrypted = Path.Combine(storage, IncrementalBackupModelConstants.BrotliAes256V1StateFile);
        var brotli = Path.Combine(storage, "compat.brotli");
        var text = Path.Combine(storage, "compat.txt");
        try
        {
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            common.EncryptionService.DecryptAes256File(encrypted, brotli, password);
            common.CompressionService.DecompressBrotliFile(brotli, text);
            return File.ReadAllText(text).TrimStart().StartsWith('{');
        }
        catch
        {
            return false;
        }
    }

    private static void WriteState(FolderStorageSettingsV2 settings, string password)
    {
        using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
        using var services = new StorageSpecificServicesIoc(common, settings);
        services.IncrementalBackupStateService.Write(password, new IncrementalBackupState());
    }

    private static bool TryRead(FolderStorageSettingsV2 settings, string password)
    {
        using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
        using var services = new StorageSpecificServicesIoc(common, settings);
        try
        {
            return services.IncrementalBackupStateService.TryRead(password, out _);
        }
        catch
        {
            return false;
        }
    }

    private static string Sha512(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA512.HashData(stream)).ToLowerInvariant();
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "butil-rotate-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, true);
        }
    }
}
