using BUtil.Interop.Tasks.Events;
using BUtil.Core.FileSystem;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Interop.Tasks.Core;
using System;

namespace BUtil.Tasks.Common.Storage;

internal class WriteIntegrityVerificationScriptsToStorageTask(StorageSpecificServicesIoc services, TaskEvents events,
    Func<(bool versionIsNeeded, IncrementalBackupState updatedState)> getIncrementedState,
    BuTask writeSourceFilesToStorageTask,
    BuTask writeStateToStorageTask,
    Func<StorageFile> getStateStorageFile) : BuTaskV2(services.CommonServices.Log, events, BUtil.Core.Localization.Resources.File_IntegrityVerificationScript_Saving)
{
    protected override void ExecuteInternal()
    {
        var (versionIsNeeded, updatedState) = getIncrementedState();
        if (!versionIsNeeded)
        {
            LogDebug("Version is not needed.");
            IsSkipped = true;
            return;
        }

        if (!writeSourceFilesToStorageTask.IsSuccess)
            throw new Exception("Writing source files to storage has failed. Skipping.");

        var storage = services.Storage;

        if (!writeStateToStorageTask.IsSuccess)
            throw new Exception("Writing state was not successfull!");

        using var tempFolder = new TempFolder();
        IntegrityVerificationScriptWriter.WriteAndUploadScripts(
            storage,
            tempFolder.Folder,
            updatedState,
            getStateStorageFile() ?? throw new Exception(),
            LogDebug);
    }
}
