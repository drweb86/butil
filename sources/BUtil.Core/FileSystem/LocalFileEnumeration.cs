using System;
using System.Collections.Generic;
using System.IO;

namespace BUtil.Core.FileSystem;

public static class LocalFileEnumeration
{
    public static bool IsLink(FileSystemInfo fileSystemInfo)
    {
        try
        {
            return fileSystemInfo.LinkTarget != null;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    public static IEnumerable<string> EnumerateFiles(string folder, SearchOption option)
    {
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException(folder);

        var pending = new Stack<string>();
        pending.Push(folder);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            foreach (var entry in EnumerateEntries(current))
            {
                if (IsLink(entry))
                    continue;

                if (entry is DirectoryInfo directoryInfo)
                {
                    if (option == SearchOption.AllDirectories)
                        pending.Push(directoryInfo.FullName);
                    continue;
                }

                if (entry is FileInfo)
                    yield return entry.FullName;
            }
        }
    }

    public static IEnumerable<string> EnumerateDirectories(string folder, string mask)
    {
        foreach (var directory in new DirectoryInfo(folder).EnumerateDirectories(mask))
        {
            if (IsLink(directory))
                continue;

            yield return directory.FullName;
        }
    }

    private static IEnumerable<FileSystemInfo> EnumerateEntries(string folder)
    {
        try
        {
            return [.. new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly)];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
    }
}
