using BUtil.Core.FileSystem;
using System.Runtime.InteropServices;

namespace BUtil.Linux.Services;

internal sealed partial class LinuxFilePermissionsService : IFilePermissionsService
{
    private const int Eexist = 17;
    private const uint OwnerOnlyDirectoryMode = 0x1C0; // 0700
    private static readonly UnixFileMode OwnerOnlyFileMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly UnixFileMode OwnerOnlyDirectoryUnixMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public bool TryCreateExclusiveDirectory(string path)
    {
        if (NativeMethods.mkdir(path, OwnerOnlyDirectoryMode) == 0)
            return true;

        var errno = Marshal.GetLastPInvokeError();
        if (errno == Eexist)
            return false;

        throw new IOException($"Unable to create directory \"{path}\" (errno {errno}).");
    }

    public void RestrictDirectoryOwnerOnly(string path)
    {
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(path, OwnerOnlyDirectoryUnixMode);
    }

    public void WriteAllTextOwnerOnly(string path, string content)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };

        if (OperatingSystem.IsLinux())
            options.UnixCreateMode = OwnerOnlyFileMode;

        using (var stream = new FileStream(path, options))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(content);
        }

        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(path, OwnerOnlyFileMode);
    }

    private static partial class NativeMethods
    {
        [LibraryImport("libc.so.6", EntryPoint = "mkdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int mkdir(string pathname, uint mode);
    }
}
