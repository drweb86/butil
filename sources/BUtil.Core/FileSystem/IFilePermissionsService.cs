namespace BUtil.Core.FileSystem;

public interface IFilePermissionsService
{
    /// <summary>
    /// Creates the directory only when the path is free.
    /// Returns false when the path already exists.
    /// </summary>
    bool TryCreateExclusiveDirectory(string path);

    void RestrictDirectoryOwnerOnly(string path);

    void WriteAllTextOwnerOnly(string path, string content);
}
