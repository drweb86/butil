using BUtil.Core.FileSystem;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using BUtil.Core.State;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BUtil.Tasks.Common.Storage;

internal static class StorageEncryptionMigration
{
    internal static readonly DateTime PartialMigrationUntilUtc = new(2027, 6, 30, 0, 0, 0, DateTimeKind.Utc);
    internal static readonly DateTime PhaseOutUtc = new(2027, 12, 25, 0, 0, 0, DateTimeKind.Utc);

    public static List<StorageFile> SelectFiles(IncrementalBackupState state, DateTime utcNow)
    {
        var allFiles = CollectStorageFiles(state);
        var pending = allFiles.Where(x => IsAES256V1(x.Key)).ToList();
        var limit = MigrationLimit(allFiles.Count, pending.Count, utcNow);
        return pending.Take(limit).Select(x => x.Value).ToList();
    }

    public static bool HasUnmigratedFiles(IncrementalBackupState state)
    {
        return CollectStorageFiles(state).Any(x => IsAES256V1(x.Key));
    }

    internal static int MigrationLimit(int allFileCount, int unmigratedCount, DateTime utcNow)
    {
        if (unmigratedCount <= 0 || allFileCount <= 0)
            return 0;

        var day = utcNow.ToUniversalTime().Date;
        if (day < PartialMigrationUntilUtc.Date)
            return Math.Min(unmigratedCount, (int)Math.Ceiling(allFileCount * 0.10));
        if (day <= PhaseOutUtc.Date)
            return unmigratedCount;
        return 0;
    }

    public static void Finish(
        StorageSpecificServicesIoc services,
        IncrementalBackupState state,
        string password,
        IReadOnlyList<MigratedStorageFile> migrated,
        Action<string> logDebug)
    {
        foreach (var item in migrated)
            ApplyMigratedName(state, item.OldName, item.NewName, item.Size, item.Hash);

        var stateFile = services.IncrementalBackupStateService.Write(password, state);
        using var tempFolder = new TempFolder();
        IntegrityVerificationScriptWriter.WriteAndUploadScripts(
            services.Storage,
            tempFolder.Folder,
            state,
            stateFile,
            logDebug);

        foreach (var item in migrated)
            services.Storage.Delete(item.OldName);
    }

    public static MigratedStorageFile MigrateFile(StorageSpecificServicesIoc services, StorageFile storageFile, Action<string> logDebug)
    {
        var oldName = storageFile.StorageRelativeFileName;
        var newName = oldName[..^SourceItemHelper.AES256V1Extension.Length] + SourceItemHelper.AES256V2Extension;
        logDebug($"Migrating {oldName} to {newName}");

        using var tempFolder = new TempFolder();
        var downloaded = Path.Combine(tempFolder.Folder, "file.aes256v1");
        services.Storage.Download(oldName, downloaded);

        var plain = Path.Combine(tempFolder.Folder, "file");
        services.CommonServices.EncryptionService.DecryptAes256File(downloaded, plain, storageFile.StoragePassword);

        var encrypted = Path.Combine(tempFolder.Folder, "file.aes256v2");
        services.CommonServices.EncryptionService.EncryptAes256File(plain, encrypted, storageFile.StoragePassword);
        var upload = services.Storage.Upload(encrypted, newName);

        var newSize = upload.StorageFileNameSize;
        var newHash = services.CommonServices.CachedHashService.GetSha512(encrypted, false);
        return new MigratedStorageFile(oldName, newName, newSize, newHash);
    }

    private static Dictionary<string, StorageFile> CollectStorageFiles(IncrementalBackupState state)
    {
        var files = new Dictionary<string, StorageFile>(StringComparer.Ordinal);
        foreach (var version in state.VersionStates)
        {
            foreach (var change in version.SourceItemChanges)
            {
                foreach (var file in change.CreatedFiles.Concat(change.UpdatedFiles))
                {
                    var name = file.StorageRelativeFileName;
                    if (!files.ContainsKey(name))
                        files[name] = file;
                }
            }
        }

        return files;
    }

    private static bool IsAES256V1(string relativeName)
    {
        return relativeName.EndsWith("." + SourceItemHelper.AES256V1Extension, StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyMigratedName(IncrementalBackupState state, string oldName, string newName, long newSize, string newHash)
    {
        foreach (var version in state.VersionStates)
        {
            foreach (var change in version.SourceItemChanges)
            {
                foreach (var file in change.CreatedFiles.Concat(change.UpdatedFiles))
                {
                    if (string.Equals(file.StorageRelativeFileName, oldName, StringComparison.Ordinal))
                        Apply(file, newName, newSize, newHash);
                }
            }
        }
    }

    private static void Apply(StorageFile file, string newName, long newSize, string newHash)
    {
        file.StorageRelativeFileName = newName;
        file.StorageFileNameSize = newSize;
        file.StorageIntegrityMethod = StorageIntegrityMethod.Sha512;
        file.StorageIntegrityMethodInfo = newHash;
        file.StorageMethod = StorageMethodNames.Aes256Encrypted;
    }
}

internal sealed record MigratedStorageFile(string OldName, string NewName, long Size, string Hash);
