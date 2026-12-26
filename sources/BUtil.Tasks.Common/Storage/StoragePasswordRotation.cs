using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.FileSystem;
using BUtil.Core.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using System;

namespace BUtil.Tasks.Common.Storage;

public static class StoragePasswordRotation
{
    public static bool StateExists(IStorageSettingsV2 storageSettings)
    {
        try
        {
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            using var services = new StorageSpecificServicesIoc(common, storageSettings);
            return services.IncrementalBackupStateService.StateExists();
        }
        catch
        {
            return false;
        }
    }

    public static bool StorageAlreadyUsesPassword(IStorageSettingsV2 storageSettings, string password)
    {
        try
        {
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            using var services = new StorageSpecificServicesIoc(common, storageSettings);
            if (!services.IncrementalBackupStateService.StateExists())
                return false;

            return services.IncrementalBackupStateService.TryRead(password, out var state) && state != null;
        }
        catch
        {
            return false;
        }
    }

    public static string? TryChange(IStorageSettingsV2 storageSettings, string oldPassword, string newPassword)
    {
        if (string.Equals(oldPassword, newPassword, StringComparison.Ordinal))
            return null;

        try
        {
            using var common = new CommonServicesIoc(new MemoryLog(), _ => { });
            using var services = new StorageSpecificServicesIoc(common, storageSettings);
            if (!services.IncrementalBackupStateService.StateExists())
                return null;

            if (CanReadState(services, newPassword))
                return null;

            if (!services.IncrementalBackupStateService.TryRead(oldPassword, out var state) || state == null)
                return "Failed to read state!";

            var stateFile = services.IncrementalBackupStateService.Write(newPassword, state);
            using var tempFolder = new TempFolder();
            IntegrityVerificationScriptWriter.WriteAndUploadScripts(
                services.Storage,
                tempFolder.Folder,
                state,
                stateFile,
                _ => { });
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static bool CanReadState(StorageSpecificServicesIoc services, string password)
    {
        try
        {
            return services.IncrementalBackupStateService.TryRead(password, out var state) && state != null;
        }
        catch
        {
            return false;
        }
    }
}
