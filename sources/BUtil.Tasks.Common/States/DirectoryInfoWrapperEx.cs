using BUtil.Core.FileSystem;
using Microsoft.Extensions.FileSystemGlobbing.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;

namespace BUtil.Tasks.Common.States;

class DirectoryInfoWrapperEx(DirectoryInfo directoryInfo, int depth = 0) : DirectoryInfoWrapper(directoryInfo)
{
    private const int MaxDepth = 256;
    private readonly DirectoryInfo _directoryInfo = directoryInfo;
    private readonly int _depth = depth;
    private readonly List<string> _skipDirectories = ["System Volume Information", "$RECYCLE.BIN", "Recovery"];

    public override IEnumerable<FileSystemInfoBase> EnumerateFileSystemInfos()
    {
        if (_directoryInfo.Exists)
        {
            IEnumerable<FileSystemInfo> fileSystemInfos;
            try
            {
                fileSystemInfos = _directoryInfo.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly);
            }
            catch (DirectoryNotFoundException)
            {
                yield break;
            }
            catch (UnauthorizedAccessException)
            {
                yield break;
            }
            catch (IOException)
            {
                yield break;
            }

            foreach (FileSystemInfo fileSystemInfo in fileSystemInfos)
            {
                if (_skipDirectories.Contains(fileSystemInfo.Name))
                    continue;

                if (LocalFileEnumeration.IsLink(fileSystemInfo))
                    continue;

                if (fileSystemInfo is DirectoryInfo directoryInfo)
                {
                    if (_depth + 1 > MaxDepth)
                        continue;

                    yield return new DirectoryInfoWrapperEx(directoryInfo, _depth + 1);
                }
                else
                    yield return new FileInfoWrapper((FileInfo)fileSystemInfo);
            }
        }
    }
}
