using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace BUtil.Core.Storages;

public static class StoragePathSecurity
{
    private const int MaxLinkDepth = 40;

    private static readonly HashSet<string> ReservedWindowsDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static string ResolveRelativePathInsideRoot(string rootPath, string? relativePath, bool allowEmpty, string paramName)
    {
        var root = Path.GetFullPath(rootPath);
        var parts = GetSafeRelativeParts(relativePath, allowEmpty, paramName);
        if (parts.Length == 0)
            return root;

        var combined = root;
        foreach (var part in parts)
            combined = Path.GetFullPath(Path.Combine(combined, part));

        var comparison = GetComparison();
        if (!IsInsideRoot(root, combined, comparison) || IsSamePath(root, combined, comparison))
            throw new SecurityException(paramName);

        EnsureResolvedPathInsideRoot(root, parts, paramName, comparison);
        return combined;
    }

    public static void EnsureSafeRelativePath(string relativePath, string paramName)
    {
        _ = GetSafeRelativeParts(relativePath, allowEmpty: true, paramName);
    }

    private static string[] GetSafeRelativeParts(string? relativePath, bool allowEmpty, string paramName)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            if (allowEmpty)
                return [];
            throw new ArgumentException("Path cannot be empty.", paramName);
        }

        if (Path.IsPathRooted(relativePath))
            throw new SecurityException(paramName);

        if (relativePath.Length >= 2 && relativePath[1] == ':')
            throw new SecurityException(paramName);

        var rawParts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var parts = new List<string>(rawParts.Length);
        foreach (var part in rawParts)
        {
            if (part == ".")
                continue;

            if (part == ".." || !IsSafePathSegment(part))
                throw new SecurityException(paramName);

            parts.Add(part);
        }

        if (parts.Count == 0)
        {
            if (allowEmpty)
                return [];
            throw new SecurityException(paramName);
        }

        return [.. parts];
    }

    private static bool IsSafePathSegment(string part)
    {
        if (!OperatingSystem.IsWindows())
            return true;

        if (part.Contains(':'))
            return false;

        if (part.EndsWith(' ') || part.EndsWith('.'))
            return false;

        var deviceName = part;
        var dot = deviceName.IndexOf('.');
        if (dot >= 0)
            deviceName = deviceName[..dot];
        deviceName = deviceName.TrimEnd(' ');
        return !ReservedWindowsDeviceNames.Contains(deviceName);
    }

    private static void EnsureResolvedPathInsideRoot(string root, string[] parts, string paramName, StringComparison comparison)
    {
        string resolvedRoot;
        try
        {
            resolvedRoot = ResolveRealPath(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            throw new SecurityException(paramName, ex);
        }

        var current = root;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            bool exists;
            try
            {
                exists = TryGetAttributes(current, out _);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new SecurityException(paramName, ex);
            }

            if (!exists)
                break;

            if (IsLink(current))
                throw new SecurityException(paramName);

            string resolvedCurrent;
            try
            {
                resolvedCurrent = ResolveRealPath(current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                throw new SecurityException(paramName, ex);
            }

            if (!IsInsideRoot(resolvedRoot, resolvedCurrent, comparison))
                throw new SecurityException(paramName);
        }
    }

    private static string ResolveRealPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var pathRoot = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(pathRoot))
            return fullPath;

        var current = pathRoot;
        var remaining = fullPath[pathRoot.Length..];
        var parts = remaining.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        var followed = 0;
        var visited = new HashSet<string>(GetComparison() == StringComparison.OrdinalIgnoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        for (var i = 0; i < parts.Length; i++)
        {
            current = Path.Combine(current, parts[i]);
            if (!TryGetAttributes(current, out _))
            {
                for (var j = i + 1; j < parts.Length; j++)
                    current = Path.Combine(current, parts[j]);
                break;
            }

            var target = TryGetLinkTarget(current);
            if (target == null)
                continue;

            followed++;
            if (followed > MaxLinkDepth)
                throw new SecurityException(path);

            if (!visited.Add(current))
                throw new SecurityException(path);

            if (!Path.IsPathRooted(target))
            {
                var parent = Path.GetDirectoryName(current);
                target = Path.Combine(parent ?? pathRoot, target);
            }

            var resolvedTarget = ResolveRealPath(target);
            current = resolvedTarget;
        }

        return Path.GetFullPath(current);
    }

    private static bool IsLink(string path)
    {
        try
        {
            return TryGetLinkTarget(path) != null;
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

    private static string? TryGetLinkTarget(string path)
    {
        if (!TryGetAttributes(path, out var attributes))
            return null;

        FileSystemInfo info = attributes.HasFlag(FileAttributes.Directory)
            ? new DirectoryInfo(path)
            : new FileInfo(path);
        return info.LinkTarget;
    }

    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            attributes = default;
            return false;
        }
    }

    private static bool IsInsideRoot(string root, string candidate, StringComparison comparison)
    {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var normalizedCandidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        if (normalizedCandidate.Equals(normalizedRoot, comparison))
            return true;

        return StartsWithRootPrefix(normalizedCandidate, normalizedRoot, comparison);
    }

    private static bool IsSamePath(string left, string right, StringComparison comparison)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(left))
            .Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), comparison);
    }

    private static bool StartsWithRootPrefix(string candidate, string root, StringComparison comparison)
    {
        // Drive roots such as C:\ and the Unix root / already end with a separator.
        // Appending another separator would look for C:\\ or // and reject every child.
        if (EndsWithDirectorySeparator(root))
            return candidate.StartsWith(root, comparison);

        if (candidate.StartsWith(root + Path.DirectorySeparatorChar, comparison))
            return true;

        return Path.DirectorySeparatorChar != Path.AltDirectorySeparatorChar
            && candidate.StartsWith(root + Path.AltDirectorySeparatorChar, comparison);
    }

    private static bool EndsWithDirectorySeparator(string path)
    {
        if (path.Length == 0)
            return false;

        var last = path[^1];
        return last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar;
    }

    private static StringComparison GetComparison()
    {
        return OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    }
}
