using BUtil.Interop.Tasks.Events;
using BUtil.Core.Misc;
using BUtil.Core.Services;
using BUtil.Core.State;
using BUtil.Interop.Tasks.Core;
using BUtil.Tasks.Common.Storage;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BUtil.Tasks.Common.States;

internal class DataStorageMaintananceTask(
    StorageSpecificServicesIoc services,
    TaskEvents events,
    Func<IncrementalBackupState> getRemoteState,
    string password) : BuTask(services.CommonServices.Log, events, BUtil.Core.Localization.Resources.DataStorage_Maintenance)
{
    private IReadOnlyList<BuTask> _children = [];

    public override void Execute()
    {
        UpdateStatus(ProcessingStatus.InProgress);

        try
        {
            LogDebug("Delete incompleted state versions...");
            var remoteState = getRemoteState();
            var allowedFolders = remoteState
                      .VersionStates
                      .Select(x => SourceItemHelper.GetVersionFolder(x.BackupDateUtc));

            var relativeFolders = services.Storage.GetFolders(string.Empty, SourceItemHelper.GetVersionFolderMask());
            var foldersToDelete = relativeFolders.Except(allowedFolders);
            foreach (var folderToDelete in foldersToDelete)
            {
                services.Storage.DeleteFolder(folderToDelete);
            }

            if (!StorageEncryptionMigration.HasUnmigratedFiles(remoteState))
            {
                UpdateTitle(BUtil.Core.Localization.Resources.DataStorage_AlreadyLatestFormat);
                LogDebug(BUtil.Core.Localization.Resources.DataStorage_AlreadyLatestFormat);
                IsSuccess = true;
                UpdateStatus(ProcessingStatus.FinishedSuccesfully);
                return;
            }

            var files = StorageEncryptionMigration.SelectFiles(remoteState, DateTime.UtcNow);
            var migrationTasks = files
                .Select(file => new MigrateStorageFileTask(services, Events, file))
                .ToList();
            _children = migrationTasks;
            Events.DuringExecutionTasksAdded(Id, migrationTasks);

            var executer = new ParallelExecuter(migrationTasks, Environment.ProcessorCount);
            executer.Wait();

            if (migrationTasks.Any(x => !x.IsSuccess))
            {
                IsSuccess = false;
                UpdateStatus(ProcessingStatus.FinishedWithErrors);
                return;
            }

            var migrated = migrationTasks.Select(x => x.Result!).ToList();
            if (migrated.Count > 0)
                StorageEncryptionMigration.Finish(services, remoteState, password, migrated, LogDebug);

            IsSuccess = true;
            UpdateStatus(ProcessingStatus.FinishedSuccesfully);
        }
        catch (Exception ex)
        {
            LogError(ExceptionHelper.ToLogString(ex));
            IsSuccess = false;
            UpdateStatus(ProcessingStatus.FinishedWithErrors);
        }
    }

    public override IEnumerable<BuTask> GetChildren()
    {
        var result = new List<BuTask>();
        foreach (var child in _children)
        {
            result.Add(child);
            result.AddRange(child.GetChildren());
        }
        return result;
    }
}
