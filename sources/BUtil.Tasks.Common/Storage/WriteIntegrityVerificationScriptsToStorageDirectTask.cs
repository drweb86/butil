using BUtil.Interop.Tasks.Events;
using BUtil.Core.FileSystem;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Interop.Tasks.Core;
using System;

namespace BUtil.Tasks.Common.Storage;

internal class WriteIntegrityVerificationScriptsToStorageDirectTask(StorageSpecificServicesIoc services, TaskEvents events,
    IncrementalBackupState incrementalBackupState,
    Func<StorageFile> getStateStorageFile) : BuTaskV2(services.CommonServices.Log, events, BUtil.Core.Localization.Resources.File_IntegrityVerificationScript_Saving)
{
    protected override void ExecuteInternal()
    {
        var storage = services.Storage;

        using var tempFolder = new TempFolder();
        IntegrityVerificationScriptWriter.WriteAndUploadScripts(
            storage,
            tempFolder.Folder,
            incrementalBackupState,
            getStateStorageFile() ?? throw new Exception(),
            LogDebug);
    }
}
