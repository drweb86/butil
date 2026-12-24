using BUtil.Core.FileSystem;
using System.Runtime.InteropServices;

namespace BUtil.Windows.Services;

internal sealed class WindowsFilePermissionsService : IFilePermissionsService
{
    private const int ErrorAlreadyExists = 183;

    public bool TryCreateExclusiveDirectory(string path)
    {
        if (NativeMethods.CreateDirectoryW(path, IntPtr.Zero))
            return true;

        var error = Marshal.GetLastPInvokeError();
        if (error == ErrorAlreadyExists)
            return false;

        throw new IOException($"Unable to create directory \"{path}\" (error {error}).");
    }

    public void RestrictDirectoryOwnerOnly(string path)
    {
        // User temp and profile folders already inherit the current user's ACL.
    }

    public void WriteAllTextOwnerOnly(string path, string content)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };

        using var stream = new FileStream(path, options);
        using var writer = new StreamWriter(stream);
        writer.Write(content);
    }

    private static class NativeMethods
    {
#pragma warning disable SYSLIB1054 // Use 'LibraryImportAttribute' instead of 'DllImportAttribute' to generate P/Invoke marshalling code at compile time
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        internal static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);
#pragma warning restore SYSLIB1054 // Use 'LibraryImportAttribute' instead of 'DllImportAttribute' to generate P/Invoke marshalling code at compile time
    }
}
