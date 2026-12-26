using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Interop.Tasks.Core;
using BUtil.Interop.Tasks.Events;

namespace BUtil.Tasks.Common.Storage;

internal class MigrateStorageFileTask(
    StorageSpecificServicesIoc services,
    TaskEvents events,
    StorageFile storageFile) : BuTaskV2(
        services.CommonServices.Log,
        events,
        string.Format(BUtil.Core.Localization.Resources.File_Migrating, storageFile.StorageRelativeFileName))
{
    public MigratedStorageFile? Result { get; private set; }

    protected override void ExecuteInternal()
    {
        Result = StorageEncryptionMigration.MigrateFile(services, storageFile, LogDebug);
    }
}
