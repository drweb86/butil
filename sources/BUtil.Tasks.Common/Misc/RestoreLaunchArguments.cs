using BUtil.Core.Misc;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace BUtil.Core.Misc;

public static class RestoreLaunchArguments
{
    public static bool TryGetRestoreStorageFolder(string[] args, [NotNullWhen(true)] out string? folder)
    {
        folder = null;
        if (args.Length != 1)
            return false;

        var argument = args[0];
        if (string.IsNullOrWhiteSpace(argument))
            return false;
        if (!argument.EndsWith(IncrementalBackupModelConstants.BrotliAes256V1StateFile, StringComparison.OrdinalIgnoreCase) &&
            !argument.EndsWith(IncrementalBackupModelConstants.BrotliAes256V2StateFile, StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var fullPath = Path.GetFullPath(argument);
            var directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directory))
                return false;

            var canonical = Path.GetFullPath(directory);
            if (!Path.IsPathFullyQualified(canonical))
                return false;

            folder = canonical;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
