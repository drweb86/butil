using BUtil.Core;
using BUtil.Core.FileSystem;
using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.Localization;
using BUtil.Core.Options;
using BUtil.Core.Services;
using BUtil.Core.Storages;
using BUtil.Storages.AzureBlob;
using BUtil.Storages.Ftps;
using BUtil.Storages.Nfs;
using BUtil.Storages.S3;
using BUtil.Storages.Samba;
using BUtil.Storages.Sftp;
using BUtil.Storages.WebDav;
using BUtil.Tasks.BUtilClient;
using BUtil.Tasks.BUtilServer;
using BUtil.Tasks.ImportMedia;
using BUtil.Tasks.IncrementalBackup;
using BUtil.Tasks.Synchronization;
using BUtil.Linux.Services;

namespace BUtil.Linux;

public class LinuxExperience : CrossPlatformExperience
{
    private readonly IOsSleepPreventionService _osSleepPreventionService = new LinuxOsSleepPreventionService();

    public override ISecretService SecretService => new LinuxSecretService();

    // TEMPORARY UNTIL 2027-06. DELETE THIS METHOD AFTER 2027-06.
    public override void MigrateSecrets(ILocalFileSystem fileSystem)
    {
        LinuxSecretService.MigrateFromMachineId(fileSystem);
    }

    public override int MinimumListenerPort => 1025;
    public override ISessionService SessionService => new LinuxSessionService();

    public override ITaskSchedulerService GetTaskSchedulerService()
    {
        return new LinuxTaskSchedulerService();
    }

    public override ITaskShortcutService GetTaskShortcutService()
    {
        return new LinuxTaskShortcutService();
    }

    public override IShowLogOnSystemLoginService? GetShowLogOnSystemLoginService()
    {
        return null;
    }

    public override IUiService UiService => new LinuxUiService();

    public override IOsSleepPreventionService OsSleepPreventionService => _osSleepPreventionService;

    public override IFolderService GetFolderService()
    {
        return new LinuxFolderService();
    }

    public override IFilePermissionsService FilePermissionsService { get; } = new LinuxFilePermissionsService();

    public override ISupportManager SupportManager => new SupportManager();

    public override void RegisterPlatformStorages()
    {
        StorageProviderRegistry.Register(
            "Folder",
            Resources.DirectoryStorage,
            new FolderStorageSettingsProvider(),
            typeof(FolderStorageSettingsV2),
            (log, s, _) => new FolderStorage(log, (FolderStorageSettingsV2)s));
        SftpStoragePlugin.Register();
        FtpsStoragePlugin.Register();
        WebDavStoragePlugin.Register();
        S3StoragePlugin.Register();
        AzureBlobStoragePlugin.Register();
        StorageProviderRegistry.Register(
            "Samba",
            "SMB/CIFS",
            new SambaStorageSettingsProvider(),
            typeof(SambaStorageSettingsV2),
            (log, s, _) => new LinuxSambaStorage(log, (SambaStorageSettingsV2)s));
        StorageProviderRegistry.Register(
            "Nfs",
            "NFS",
            new NfsStorageSettingsProvider(),
            typeof(NfsStorageSettingsV2),
            (log, s, _) => new LinuxNfsStorage(log, (NfsStorageSettingsV2)s));
    }

    public override void RegisterPlatformTasks()
    {
        IncrementalBackupTaskPlugin.Register();
        SynchronizationTaskPlugin.Register();
        ImportMediaTaskPlugin.Register();
        BUtilServerTaskPlugin.Register();
        BUtilClientTaskPlugin.Register();
    }
}
