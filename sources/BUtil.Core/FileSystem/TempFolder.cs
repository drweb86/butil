using System;
using System.IO;

namespace BUtil.Core.FileSystem;

public class TempFolder : IDisposable
{
    private const int MaxCreateAttempts = 32;

    public string Folder { get; private set; }

    public TempFolder(string? baseFolder = null)
    {
        Folder = baseFolder == null
            ? CreatePrivateTempDirectory()
            : CreatePrivateDirectoryUnder(baseFolder);
    }

    private static IFilePermissionsService Permissions =>
        PlatformSpecificExperience.Instance.FilePermissionsService;

    private static string CreatePrivateTempDirectory()
    {
        var folder = Directory.CreateTempSubdirectory("butil-").FullName;
        try
        {
            EnsureOwnerOnlyDirectory(folder);
            return folder;
        }
        catch
        {
            TryDeleteDirectory(folder);
            throw;
        }
    }

    private static string CreatePrivateDirectoryUnder(string baseFolder)
    {
        if (string.IsNullOrWhiteSpace(baseFolder))
            throw new ArgumentException("Base folder is required.", nameof(baseFolder));

        FileHelper.EnsureFolderCreated(baseFolder);

        for (var attempt = 0; attempt < MaxCreateAttempts; attempt++)
        {
            var folder = Path.Combine(baseFolder, ".butil-" + Path.GetRandomFileName());
            if (!Permissions.TryCreateExclusiveDirectory(folder))
                continue;

            try
            {
                EnsureOwnerOnlyDirectory(folder);
                return folder;
            }
            catch
            {
                TryDeleteDirectory(folder);
                throw;
            }
        }

        throw new IOException($"Unable to create a private temporary directory under \"{baseFolder}\".");
    }

    private static void EnsureOwnerOnlyDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        if (directory.LinkTarget != null)
            throw new IOException($"Temporary directory \"{path}\" is a link.");

        Permissions.RestrictDirectoryOwnerOnly(path);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch
        {
            // Best effort after a failed create.
        }
    }

#pragma warning disable CA1816 // Dispose methods should call SuppressFinalize
    public void Dispose()
#pragma warning restore CA1816 // Dispose methods should call SuppressFinalize
    {
        Directory.Delete(Folder, true);
    }
}
