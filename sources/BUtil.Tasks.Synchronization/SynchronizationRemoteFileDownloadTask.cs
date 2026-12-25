using BUtil.Interop.Tasks.Events;
using BUtil.Core.FileSystem;
using BUtil.Core.Localization;
using BUtil.Core.State;
using BUtil.Core.Storages;
using BUtil.Tasks.Synchronization.Synchronization;
using BUtil.Interop.Tasks.Core;
using System.Linq;

namespace BUtil.Core.TasksTree.Synchronization;

class SynchronizationRemoteFileDownloadTask : BuTaskV2
{
    private readonly SynchronizationServices _synchronizationServices;
    private readonly StorageFile _storageFile;
    private readonly string _localFolder;
    private readonly string _relativeFileName;

    public SynchronizationRemoteFileDownloadTask(SynchronizationServices synchronizationServices, TaskEvents events,
        SynchronizationModel model, string relativeFileName)
    : base(
        synchronizationServices.CommonServices.Log,
        events,
        string.Format(Resources.File_Saving, relativeFileName))
    {
        var actualRemoteRelativeFileName = FileHelper.Combine(FileHelper.NormalizeRelativePath(model.TaskOptions.RepositorySubfolder), relativeFileName);
        var actualRemoteFile = FileHelper.Combine('\\', model.RemoteSourceItem.Target, actualRemoteRelativeFileName);
        _storageFile = model.RemoteStorageFiles.Single(x => FileHelper.CompareFileNames(x.FileState.FileName, actualRemoteFile));
        _synchronizationServices = synchronizationServices;
        _localFolder = model.TaskOptions.LocalFolder;
        _relativeFileName = relativeFileName;
        _ = StoragePathSecurity.ResolveRelativePathInsideRoot(_localFolder, _relativeFileName, allowEmpty: false, nameof(relativeFileName));
    }

    protected override void ExecuteInternal()
    {
        _synchronizationServices.StorageSpecificServices.ApplicationStorageService.Download(_storageFile, _localFolder, _relativeFileName);
    }
}
