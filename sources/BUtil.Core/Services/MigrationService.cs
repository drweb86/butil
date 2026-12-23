using BUtil.Core.FileSystem;
using BUtil.Core.Logs;
using System;
using System.IO;

namespace BUtil.Core.Services;

public sealed class MigrationService(ILocalFileSystem fileSystem)
{
    private readonly string _folder = Path.Combine(Directories.UserDataFolder, "Migrations");

    public void RunAll()
    {
        RunOnce("CreateTaskShortcuts", CreateTaskShortcuts);
        // TEMPORARY UNTIL 2027-06. DELETE THIS CALL AND MigrateLinuxUserSecretKey AFTER 2027-06.
        RunOnce("LinuxUserSecretKey", MigrateLinuxUserSecretKey);
        PlatformSpecificExperience.Instance.SupportManager.UpdateInstallationFolder();
    }

    public void RunOnce(string migrationName, Action migration)
    {
        fileSystem.EnsureFolderCreated(_folder);

        var markerFile = Path.Combine(_folder, migrationName);
        if (fileSystem.FileExists(markerFile))
            return;

        migration();
        fileSystem.WriteAllText(markerFile, DateTimeOffset.UtcNow.ToString("O"));
    }

    private void CreateTaskShortcuts()
    {
        var taskShortcutService = PlatformSpecificExperience.Instance.GetTaskShortcutService();
        foreach (var taskName in new TaskStore(fileSystem).GetNames())
            taskShortcutService.CreateOrUpdate(taskName);
    }

    // TEMPORARY UNTIL 2027-06. DELETE THIS METHOD AFTER 2027-06.
    private void MigrateLinuxUserSecretKey()
    {
        PlatformSpecificExperience.Instance.MigrateSecrets(fileSystem);
    }
}
