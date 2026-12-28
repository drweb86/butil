using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Core.Storages;
using BUtil.Core.TasksTree.States;
using BUtil.Interop.Tasks;
using BUtil.Interop.Tasks.Events;
using BUtil.Tasks.Common.States;
using BUtil.Tasks.Common.Storage;
using BUtil.Tasks.IncrementalBackup;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace BUtil.Tests.Tasks.IncrementalBackup;

[TestClass]
[DoNotParallelize]
public class V1StateRestoreAndDeleteTests
{
    private const string Password = "v1-state-restore-password";

    [ModuleInitializer]
    internal static void RegisterFolderStorageAndIncrementalTask()
    {
        StorageProviderRegistry.Register(
            "Folder",
            "Folder",
            new FolderStorageSettingsProvider(),
            typeof(FolderStorageSettingsV2),
            (log, settings, _) => new FolderStorage(log, (FolderStorageSettingsV2)settings));
        IncrementalBackupTaskPlugin.Register();
    }

    [TestMethod]
    public void Restore_V1StateAndV1Files_RestoresEveryVersion()
    {
        using var env = BackupEnvironment.CreateThreeVersions();
        env.DowngradeToV1();

        Assert.IsTrue(File.Exists(Path.Combine(env.Storage, IncrementalBackupModelConstants.BrotliAes256V1StateFile)));
        Assert.IsFalse(File.Exists(Path.Combine(env.Storage, IncrementalBackupModelConstants.BrotliAes256V2StateFile)));
        Assert.IsTrue(Directory.EnumerateFiles(env.Storage, "*.aes256v1", SearchOption.AllDirectories)
            .Any(path => !path.EndsWith(IncrementalBackupModelConstants.BrotliAes256V1StateFile, StringComparison.OrdinalIgnoreCase)));

        var opened = OpenState(env.Settings);
        Assert.AreEqual(3, opened.VersionStates.Count);
        Assert.IsTrue(opened.VersionStates
            .SelectMany(version => version.SourceItemChanges)
            .SelectMany(change => change.CreatedFiles.Concat(change.UpdatedFiles))
            .All(file => file.StorageRelativeFileName.EndsWith(".aes256v1", StringComparison.OrdinalIgnoreCase)));

        for (var i = 0; i < opened.VersionStates.Count; i++)
            RestoreVersion(env.Settings, opened, opened.VersionStates[i], env.Snapshots[i], $"restore v1 version {i + 1}");
    }

    [TestMethod]
    public void DeleteVersion_V1StateAndV1Files_KeepsRemainingVersionsRestorable()
    {
        using var env = BackupEnvironment.CreateThreeVersions();
        env.DowngradeToV1();

        var opened = OpenState(env.Settings);
        var first = opened.VersionStates[0];
        var log = new MemoryLog();
        var delete = new DeleteIncrementalBackupVersionrRootTask(
            log,
            new TaskEvents(),
            opened,
            new IncrementalBackupModelOptionsV2 { Password = Password },
            first,
            env.Settings,
            _ => { });
        delete.Execute();
        Assert.IsTrue(delete.IsSuccess, log.ToString());

        Assert.IsTrue(File.Exists(Path.Combine(env.Storage, IncrementalBackupModelConstants.BrotliAes256V2StateFile)));
        Assert.IsFalse(opened.VersionStates.Any(version => version.BackupDateUtc == first.BackupDateUtc));

        var remaining = OpenState(env.Settings);
        Assert.AreEqual(2, remaining.VersionStates.Count);
        RestoreVersion(env.Settings, remaining, remaining.VersionStates[0], env.Snapshots[1], "restore version after v1 delete");
        RestoreVersion(env.Settings, remaining, remaining.VersionStates[1], env.Snapshots[2], "restore latest after v1 delete");
    }

    private static IncrementalBackupState OpenState(FolderStorageSettingsV2 settings)
    {
        var log = new MemoryLog();
        var open = new GetExistingVersionStateFromStorageRootTask(log, new TaskEvents(), settings, Password, _ => { });
        open.Execute();
        Assert.IsTrue(open.IsSuccess, log.ToString());
        return open.StorageState ?? throw new InvalidOperationException("State was not loaded.");
    }

    private static void RestoreVersion(
        FolderStorageSettingsV2 settings,
        IncrementalBackupState state,
        VersionState version,
        IReadOnlyDictionary<string, byte[]> expected,
        string step)
    {
        var change = version.SourceItemChanges.Single();
        var files = SourceItemHelper.BuildVersionFiles(state, change.SourceItem, version);
        var destination = Path.Combine(Path.GetTempPath(), "butil-v1-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);
        try
        {
            var log = new MemoryLog();
            var restore = new WriteStorageFilesToSourceFileRootTask(log, new TaskEvents(), settings, change.SourceItem, files, destination, _ => { });
            restore.Execute();
            Assert.IsTrue(restore.IsSuccess, $"{step}{Environment.NewLine}{log}");
            foreach (var (relative, content) in expected)
            {
                var path = Path.Combine(destination, relative);
                Assert.IsTrue(File.Exists(path), $"{step}: missing {relative}");
                CollectionAssert.AreEqual(content, File.ReadAllBytes(path), $"{step}: {relative}");
            }
            Assert.AreEqual(expected.Count, Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Length, step);
        }
        finally
        {
            if (Directory.Exists(destination))
                Directory.Delete(destination, true);
        }
    }

    private sealed class BackupEnvironment : IDisposable
    {
        private BackupEnvironment(string root, string storage, string source, FolderStorageSettingsV2 settings)
        {
            Root = root;
            Storage = storage;
            Source = source;
            Settings = settings;
        }

        public string Root { get; }
        public string Storage { get; }
        public string Source { get; }
        public FolderStorageSettingsV2 Settings { get; }
        public List<Dictionary<string, byte[]>> Snapshots { get; } = [];

        public static BackupEnvironment CreateThreeVersions()
        {
            var root = Path.Combine(Path.GetTempPath(), "butil-v1-state-" + Guid.NewGuid().ToString("N"));
            var storage = Path.Combine(root, "storage");
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(storage);
            Directory.CreateDirectory(source);
            var env = new BackupEnvironment(root, storage, source, new FolderStorageSettingsV2 { DestinationFolder = storage });

            env.Write("keep.txt", "keep-v1"u8.ToArray());
            env.Write("change.txt", "change-v1"u8.ToArray());
            env.RunBackup();
            env.Snapshots.Add(env.Snap());

            Thread.Sleep(1200);
            env.Write("change.txt", "change-v2"u8.ToArray());
            env.Write("added.txt", "added-v2"u8.ToArray());
            env.RunBackup();
            env.Snapshots.Add(env.Snap());

            Thread.Sleep(1200);
            File.Delete(Path.Combine(source, "keep.txt"));
            env.Write("change.txt", "change-v3"u8.ToArray());
            env.RunBackup();
            env.Snapshots.Add(env.Snap());
            return env;
        }

        public void DowngradeToV1()
        {
            var state = ReadV2State();
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            var rewritten = new Dictionary<string, StorageFile>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in state.VersionStates
                .SelectMany(version => version.SourceItemChanges)
                .SelectMany(change => change.CreatedFiles.Concat(change.UpdatedFiles)))
            {
                if (rewritten.TryGetValue(file.StorageRelativeFileName, out var already))
                {
                    CopyStorage(already, file);
                    continue;
                }

                var v2Path = Path.Combine(Storage, file.StorageRelativeFileName.Replace('/', Path.DirectorySeparatorChar));
                var plain = Path.Combine(Root, "plain-" + Guid.NewGuid().ToString("N"));
                var v1Relative = Path.ChangeExtension(file.StorageRelativeFileName, SourceItemHelper.AES256V1Extension)!;
                var v1Path = Path.Combine(Storage, v1Relative.Replace('/', Path.DirectorySeparatorChar));
                common.EncryptionService.DecryptAes256File(v2Path, plain, file.StoragePassword);
                EncryptionServiceV1.EncryptFile(plain, v1Path, file.StoragePassword);
                File.Delete(plain);
                File.Delete(v2Path);

                file.StorageRelativeFileName = v1Relative.Replace('\\', '/');
                file.StorageFileNameSize = new FileInfo(v1Path).Length;
                file.StorageIntegrityMethodInfo = Convert.ToHexString(SHA512.HashData(File.ReadAllBytes(v1Path))).ToLowerInvariant();
                rewritten[v1Relative] = file;
            }

            WriteV1State(state, common);
        }

        private IncrementalBackupState ReadV2State()
        {
            var statePath = Path.Combine(Storage, IncrementalBackupModelConstants.BrotliAes256V2StateFile);
            var temp = Path.Combine(Root, "read-state");
            Directory.CreateDirectory(temp);
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            var brotli = Path.Combine(temp, "state.brotli");
            var json = Path.Combine(temp, "state.json");
            common.EncryptionService.DecryptAes256File(statePath, brotli, Password);
            common.CompressionService.DecompressBrotliFile(brotli, json);
            return JsonSerializer.Deserialize<IncrementalBackupState>(File.ReadAllText(json))
                ?? throw new InvalidOperationException("Could not read the v2 state.");
        }

        private void WriteV1State(IncrementalBackupState state, CommonServicesIoc common)
        {
            var json = Path.Combine(Root, "legacy-state.json");
            var brotli = Path.Combine(Root, "legacy-state.brotli");
            var encrypted = Path.Combine(Storage, IncrementalBackupModelConstants.BrotliAes256V1StateFile);
            File.WriteAllText(json, JsonSerializer.Serialize(state));
            common.CompressionService.CompressBrotliFile(json, brotli);
            EncryptionServiceV1.EncryptFile(brotli, encrypted, Password);

            var v2 = Path.Combine(Storage, IncrementalBackupModelConstants.BrotliAes256V2StateFile);
            if (File.Exists(v2))
                File.Delete(v2);
        }

        private void RunBackup()
        {
            var log = new MemoryLog();
            var task = new TaskV2
            {
                Name = "v1-state-restore",
                Model = new IncrementalBackupModelOptionsV2
                {
                    To = Settings,
                    Items = [new SourceItemV2(Source, true)],
                    Password = Password,
                },
            };
            var root = TaskProviderRegistry.Create(log, task, new TaskEvents(), _ => { });
            root.Execute();
            Assert.IsTrue(root.IsSuccess, log.ToString());
        }

        private void Write(string relative, byte[] content)
        {
            File.WriteAllBytes(Path.Combine(Source, relative), content);
        }

        private Dictionary<string, byte[]> Snap()
        {
            return Directory.GetFiles(Source)
                .ToDictionary(path => Path.GetFileName(path)!, File.ReadAllBytes, StringComparer.Ordinal);
        }

        private static void CopyStorage(StorageFile from, StorageFile to)
        {
            to.StorageRelativeFileName = from.StorageRelativeFileName;
            to.StorageFileNameSize = from.StorageFileNameSize;
            to.StorageIntegrityMethodInfo = from.StorageIntegrityMethodInfo;
            to.StoragePassword = from.StoragePassword;
            to.StorageMethod = from.StorageMethod;
        }

        public void Dispose()
        {
            if (!Directory.Exists(Root))
                return;
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(Root, true);
        }
    }
}
