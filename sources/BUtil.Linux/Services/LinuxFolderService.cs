using BUtil.Core.Localization;
using BUtil.Core.Services;
using System.Diagnostics;

namespace BUtil.Linux.Services;

internal class LinuxFolderService : IFolderService
{
    public IEnumerable<string> GetDefaultBackupFolders()
    {
        return [
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        ];
    }

    public string GetDefaultSynchronizationFolder()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    public string GetDefaultMediaImportFolder()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    public void OpenFolderInShell(string folder)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "xdg-open",
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(folder);
        Process.Start(startInfo);
    }
    public void OpenFileInShell(string file)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "nautilus",
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("--select");
        startInfo.ArgumentList.Add(file);
        Process.Start(startInfo);
    }

    public string GetStorageItemExcludePatternHelp()
    {
        return Resources.StorageItem_ExcludePattern_Help
            .Replace("d:\\temp", "/**/.*")
            .Replace("d:", string.Empty)
            .Replace("\\", "/");
    }
}
