using BUtil.Interop.Tasks.Events;
using BUtil.Tasks.Synchronization;
using BUtil.Core.Localization;
using BUtil.Core.Misc;
using BUtil.Tasks.Synchronization.Synchronization;
using BUtil.Interop.Tasks.Core;
using BUtil.Tasks.Common.States;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BUtil.Core.TasksTree.Synchronization;

internal class SynchronizationAllStatesReadTask : SequentialBuTask
{
    private readonly SynchronizationServices _synchronizationServices;
    private readonly SynchronizationModel _model;

    private readonly SynchronizationLocalStateLoadTask _synchronizationLocalStateLoadTask;
    private readonly GetStateOfSourceItemTask _setStateOfSourceItemTask;
    private readonly RemoteStateLoadTask _remoteStateLoadTask;

    public SynchronizationAllStatesReadTask(
        SynchronizationServices synchronizationServices, 
        TaskEvents events,
        SynchronizationModel model) : 
        base(synchronizationServices.CommonServices.Log, events, Resources.State_LoadFromEverywhere)
    {
        _synchronizationServices = synchronizationServices;
        _model = model;

        var tasks = new List<BuTask>();

        _synchronizationLocalStateLoadTask = new SynchronizationLocalStateLoadTask(_synchronizationServices, Events);
        tasks.Add(_synchronizationLocalStateLoadTask);

        _setStateOfSourceItemTask = new GetStateOfSourceItemTask(Events, _model.LocalSourceItem, [], synchronizationServices.CommonServices);
        tasks.Add(_setStateOfSourceItemTask);

        _remoteStateLoadTask = new RemoteStateLoadTask(synchronizationServices.StorageSpecificServices, Events, model.TaskOptions.Password);
        tasks.Add(_remoteStateLoadTask);

        if (model.TaskOptions.SynchronizationMode != SynchronizationTaskModelMode.Read)
        {
            var deleteUnversionedFilesStorageTask = new DataStorageMaintananceTask(synchronizationServices.StorageSpecificServices, Events, _remoteStateLoadTask.GetSuccessResult, model.TaskOptions.Password);
            tasks.Add(deleteUnversionedFilesStorageTask);
        }

        Children = tasks;
    }

    public override void Execute()
    {
        UpdateStatus(ProcessingStatus.InProgress);
        try
        {
            base.Execute();
            UpdateStatus(IsSuccess ? ProcessingStatus.FinishedSuccesfully : ProcessingStatus.FinishedWithErrors);
            if (IsSuccess)
            {
                _model.RemoteState = GetRemoteState();
                _model.RemoteStorageState = _remoteStateLoadTask.GetSuccessResult();

                var lastVersion = _model.RemoteStorageState.VersionStates
                    .OrderByDescending(x => x.BackupDateUtc)
                    .FirstOrDefault();

                _model.RemoteSourceItem = lastVersion?.SourceItemChanges.SingleOrDefault(x => SynchronizationHelper.IsSynchronizationSourceItem(x.SourceItem))?.SourceItem ?? SynchronizationModel.CreateVirtualSourceItem();

                _model.RemoteStorageFiles = lastVersion != null
                    ? SourceItemHelper.BuildVersionFiles(
                        _model.RemoteStorageState,
                        _model.RemoteSourceItem,
                        lastVersion)
                    : [];
                _model.LocalState = GetLocalState();
                _model.ActualFiles = GetActualFiles();
            }
        }
        catch (Exception ex)
        {
            LogError(ExceptionHelper.ToLogString(ex));
            UpdateStatus(ProcessingStatus.FinishedWithErrors);
        }
    }

    private SynchronizationState GetActualFiles()
    {
        if (!_setStateOfSourceItemTask.IsSuccess)
        {
            throw new InvalidOperationException("Source item state population has failed!");
        }

        var state = _setStateOfSourceItemTask.SourceItemState ?? throw new InvalidOperationException("Source item state is corrupted (null)!");
        return new SynchronizationState()
        {
            FileSystemEntries = [.. state.FileStates.Select(x => new SynchronizationStateFile(state.SourceItem, x))],
        };
    }

    private SynchronizationState GetLocalState()
    {
        var storageState = _remoteStateLoadTask.GetSuccessResult();
        if (storageState.VersionStates.Count == 0)
        {
            LogDebug("Remote version state is missing => treating local state as empty to avoid data loss!");

            return new SynchronizationState();
        }

        var synchronizationState = _synchronizationLocalStateLoadTask.GetSuccessResult();
        if (synchronizationState == null)
        {
            LogDebug("Local state is missing!");
            return new SynchronizationState();
        }

        return synchronizationState;
    }

    private SynchronizationState GetRemoteState()
    {
        var remoteState = _remoteStateLoadTask.GetSuccessResult();

        if (remoteState == null)
        {
            LogDebug("Remote state is missing!");
            return new SynchronizationState();
        }

        var state = remoteState.LastSourceItemStates.SingleOrDefault(x => SynchronizationHelper.IsSynchronizationSourceItem(x.SourceItem));
        if (state == null)
        {
            LogDebug("Remote state source item state is missing!");
            return new SynchronizationState();
        }
        return new SynchronizationState()
        {
            FileSystemEntries = [.. state.FileStates.Select(x => new SynchronizationStateFile(state.SourceItem, x))],
        };
    }
}
