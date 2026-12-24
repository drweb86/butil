using BUtil.Core;
using System;
using System.Diagnostics.CodeAnalysis;

namespace BUtil.Core.FileSystem;

public static class DesktopLaunchArguments
{
    public static bool TryGetLaunchTaskName(string[] args, [NotNullWhen(true)] out string? taskName)
    {
        taskName = null;
        if (args.Length != 2)
            return false;
        if (!args[0].Cmp(TasksAppArguments.LaunchTask))
            return false;

        var prefix = TasksAppArguments.RunTask + "=";
        if (!args[1].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        taskName = args[1][prefix.Length..];
        return true;
    }
}
