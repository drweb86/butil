using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Core.Storages;
using BUtil.Interop.Tasks;
using BUtil.Tasks.Common.Storage;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Tests.Tasks.IncrementalBackup;

[TestClass]
public class StorageEncryptionMigrationTests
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
    public void MigrationLimit_UsesTenPercentBeforeCutoffAndAllFilesUntilPhaseOut()
    {
        Assert.AreEqual(1, StorageEncryptionMigration.MigrationLimit(1, 1, new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(1, StorageEncryptionMigration.MigrationLimit(10, 10, new DateTime(2027, 6, 29, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(2, StorageEncryptionMigration.MigrationLimit(11, 11, new DateTime(2027, 6, 29, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(10, StorageEncryptionMigration.MigrationLimit(100, 40, new DateTime(2027, 6, 29, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(4, StorageEncryptionMigration.MigrationLimit(100, 4, new DateTime(2027, 6, 29, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(11, StorageEncryptionMigration.MigrationLimit(11, 11, new DateTime(2027, 6, 30, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(11, StorageEncryptionMigration.MigrationLimit(11, 11, new DateTime(2027, 12, 25, 0, 0, 0, DateTimeKind.Utc)));
        Assert.AreEqual(0, StorageEncryptionMigration.MigrationLimit(11, 11, new DateTime(2027, 12, 26, 0, 0, 0, DateTimeKind.Utc)));
    }

    [TestMethod]
    public void Migrate_RewritesTenPercentThenRemainingFiles()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };
        var state = WriteLegacyStorage(dir.Path, settings, fileCount: 10);

        using (var common = new CommonServicesIoc(new MemoryLog(), _ => { }))
        using (var services = new StorageSpecificServicesIoc(common, settings))
        {
            RunMigration(services, state, new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc));
        }

        Assert.AreEqual(1, CountDataV2(dir.Path));
        Assert.AreEqual(9, CountDataV1(dir.Path));
        Assert.IsTrue(TryRead(settings, "migration-password", out var afterPartial));
        Assert.AreEqual(1, Names(afterPartial!).Count(x => x.EndsWith(".aes256v2", StringComparison.Ordinal)));
        Assert.AreEqual(9, Names(afterPartial!).Count(x => x.EndsWith(".aes256v1", StringComparison.Ordinal)));
        AssertFilesReadable(dir.Path, settings);

        using (var common = new CommonServicesIoc(new MemoryLog(), _ => { }))
        using (var services = new StorageSpecificServicesIoc(common, settings))
        {
            Assert.IsTrue(services.IncrementalBackupStateService.TryRead("migration-password", out var current));
            RunMigration(services, current!, new DateTime(2027, 6, 30, 0, 0, 0, DateTimeKind.Utc));
        }

        Assert.AreEqual(10, CountDataV2(dir.Path));
        Assert.AreEqual(0, CountDataV1(dir.Path));
        Assert.IsTrue(File.Exists(Path.Combine(dir.Path, IncrementalBackupModelConstants.BrotliAes256V1StateFile)));
        Assert.IsTrue(TryRead(settings, "migration-password", out var afterFull));
        Assert.AreEqual(10, Names(afterFull!).Count(x => x.EndsWith(".aes256v2", StringComparison.Ordinal)));
        AssertFilesReadable(dir.Path, settings);

        var script = File.ReadAllText(Directory.GetFiles(dir.Path, "*.ps1").Single());
        StringAssert.Contains(script, ".aes256v2");
        Assert.IsFalse(Names(afterFull!).Any(name => script.Contains(name.Replace(".aes256v2", ".aes256v1"), StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Maintenance_KeepsEveryFileReadable()
    {
        using var dir = new TempDir();
        var settings = new FolderStorageSettingsV2 { DestinationFolder = dir.Path };
        var state = WriteLegacyStorage(dir.Path, settings, fileCount: 10);
        var shared = state.VersionStates[0].SourceItemChanges.First().CreatedFiles.First();
        state.VersionStates.Add(new VersionState(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), [
            new SourceItemChanges(new SourceItemV2(), [], [shared], [])
        ]));

        using (var common = new CommonServicesIoc(new MemoryLog(), _ => { }))
        using (var services = new StorageSpecificServicesIoc(common, settings))
        {
            services.IncrementalBackupStateService.Write("migration-password", state);
            var task = new BUtil.Tasks.Common.States.DataStorageMaintananceTask(
                services,
                new BUtil.Interop.Tasks.Events.TaskEvents(),
                () => state,
                "migration-password");
            task.Execute();
            Assert.IsTrue(task.IsSuccess);
        }

        Assert.IsTrue(CountDataV2(dir.Path) >= 1);
        AssertFilesReadable(dir.Path, settings);
        Assert.IsTrue(TryRead(settings, "migration-password", out var migrated));
        var names = migrated!.VersionStates
            .SelectMany(x => x.SourceItemChanges)
            .SelectMany(x => x.CreatedFiles.Concat(x.UpdatedFiles))
            .Select(x => x.StorageRelativeFileName)
            .Where(x => x.Contains("00.", StringComparison.Ordinal))
            .Distinct()
            .ToList();
        Assert.AreEqual(1, names.Count);
    }

    private static void AssertFilesReadable(string storage, FolderStorageSettingsV2 settings)
    {
        Assert.IsTrue(TryRead(settings, "migration-password", out var state));
        using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
        using var services = new StorageSpecificServicesIoc(common, settings);
        foreach (var file in state!.VersionStates.SelectMany(x => x.SourceItemChanges).SelectMany(x => x.CreatedFiles.Concat(x.UpdatedFiles)))
        {
            var downloaded = Path.Combine(storage, "check-" + Guid.NewGuid().ToString("N"));
            var plain = downloaded + ".plain";
            services.Storage.Download(file.StorageRelativeFileName, downloaded);
            services.CommonServices.EncryptionService.DecryptAes256File(downloaded, plain, file.StoragePassword);
            var index = int.Parse(Path.GetFileName(file.StorageRelativeFileName)[..2]);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes($"legacy-file-{index}"), File.ReadAllBytes(plain));
            File.Delete(downloaded);
            File.Delete(plain);
        }
    }

    private static void RunMigration(StorageSpecificServicesIoc services, IncrementalBackupState state, DateTime utcNow)
    {
        var files = StorageEncryptionMigration.SelectFiles(state, utcNow);
        Assert.IsNotEmpty(files);
        var migrated = files.Select(file => StorageEncryptionMigration.MigrateFile(services, file, _ => { })).ToList();
        StorageEncryptionMigration.Finish(services, state, "migration-password", migrated, _ => { });
    }

    private static IncrementalBackupState WriteLegacyStorage(string storage, FolderStorageSettingsV2 settings, int fileCount)
    {
        var state = new IncrementalBackupState();
        var created = new List<StorageFile>();
        var folder = "2026-01-01-T-00-00-00";
        Directory.CreateDirectory(Path.Combine(storage, folder));

        using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
        for (var i = 0; i < fileCount; i++)
        {
            var plain = Path.Combine(storage, $"plain-{i}.txt");
            var content = Encoding.UTF8.GetBytes($"legacy-file-{i}");
            File.WriteAllBytes(plain, content);
            var relative = $"{folder}/{i:D2}.aes256v1";
            var encrypted = Path.Combine(storage, relative.Replace('/', Path.DirectorySeparatorChar));
            var filePassword = $"file-password-{i}";
            EncryptionServiceV1.EncryptFile(plain, encrypted, filePassword);
            created.Add(new StorageFile
            {
                FileState = new FileState(plain, DateTime.UtcNow, content.Length, Convert.ToHexString(SHA512.HashData(content)).ToLowerInvariant()),
                StorageRelativeFileName = relative,
                StorageFileNameSize = new FileInfo(encrypted).Length,
                StorageMethod = StorageMethodNames.Aes256Encrypted,
                StorageIntegrityMethod = StorageIntegrityMethod.Sha512,
                StorageIntegrityMethodInfo = Convert.ToHexString(SHA512.HashData(File.ReadAllBytes(encrypted))).ToLowerInvariant(),
                StoragePassword = filePassword,
            });
            File.Delete(plain);
        }

        state.VersionStates.Add(new VersionState(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), [
            new SourceItemChanges(new SourceItemV2(), [], [], created)
        ]));

        using var services = new StorageSpecificServicesIoc(common, settings);
        services.IncrementalBackupStateService.Write("migration-password", state);
        return state;
    }

    private static bool TryRead(FolderStorageSettingsV2 settings, string password, out IncrementalBackupState? state)
    {
        using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
        using var services = new StorageSpecificServicesIoc(common, settings);
        return services.IncrementalBackupStateService.TryRead(password, out state);
    }

    private static IEnumerable<string> Names(IncrementalBackupState state) =>
        state.VersionStates.SelectMany(x => x.SourceItemChanges).SelectMany(x => x.CreatedFiles).Select(x => x.StorageRelativeFileName);

    private static int CountDataV2(string storage) =>
        Directory.GetFiles(storage, "*.aes256v2", SearchOption.AllDirectories)
            .Count(x => !string.Equals(Path.GetFileName(x), IncrementalBackupModelConstants.BrotliAes256V2StateFile, StringComparison.OrdinalIgnoreCase));

    private static int CountDataV1(string storage) =>
        Directory.GetFiles(storage, "*.aes256v1", SearchOption.AllDirectories)
            .Count(x => !string.Equals(Path.GetFileName(x), IncrementalBackupModelConstants.BrotliAes256V1StateFile, StringComparison.OrdinalIgnoreCase));

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "butil-migrate-" + Guid.NewGuid().ToString("N"));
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
