using System;
using System.IO;

namespace BUtil.Core.FileSystem;

public static class PrivateStorage
{
    private static readonly UnixFileMode OwnerOnlyFileMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly UnixFileMode OwnerOnlyDirectoryMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static void EnsurePrivateDirectory(string path)
    {
        FileHelper.EnsureFolderCreated(path);
        RestrictDirectory(path);
    }

    public static void RestrictDirectory(string path)
    {
        if (!Directory.Exists(path) || OperatingSystem.IsWindows())
            return;

        File.SetUnixFileMode(path, OwnerOnlyDirectoryMode);
    }

    public static void RestrictFile(string path)
    {
        if (!File.Exists(path) || OperatingSystem.IsWindows())
            return;

        File.SetUnixFileMode(path, OwnerOnlyFileMode);
    }

    public static void WriteAllText(string path, string content)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
            EnsurePrivateDirectory(folder);

        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = OwnerOnlyFileMode;

        using (var stream = new FileStream(path, options))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(content);
        }

        RestrictFile(path);
    }

    public static StreamWriter AppendText(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.Append,
            Access = FileAccess.Write,
            Share = FileShare.Read,
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = OwnerOnlyFileMode;

        var stream = new FileStream(path, options);
        RestrictFile(path);
        return new StreamWriter(stream);
    }

    public static FileStream CreateFile(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
            EnsurePrivateDirectory(folder);

        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = OwnerOnlyFileMode;

        var stream = new FileStream(path, options);
        RestrictFile(path);
        return stream;
    }
}
