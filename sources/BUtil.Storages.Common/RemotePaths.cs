using System;
using System.Security;

namespace BUtil.Core.Storages;

/// <summary>
/// Relative names used by object storage: separators are normalized,
/// and a path may not climb out of the destination root.
/// </summary>
public static class RemotePaths
{
    public static string NormalizeRelative(string? path, bool allowEmpty = false)
    {
        if (!TryNormalizeRelative(path, allowEmpty, out var normalized))
            throw new SecurityException("Relative path escapes the destination folder.");
        return normalized;
    }

    public static bool IsValidRelative(string? path, bool allowEmpty = false)
    {
        return TryNormalizeRelative(path, allowEmpty, out _);
    }

    public static bool TryNormalizeRelative(string? path, bool allowEmpty, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
            return allowEmpty;

        if (ContainsControlChars(path))
            return false;

        var candidate = path.Replace('\\', '/');
        if (candidate.StartsWith('/') || (candidate.Length >= 2 && candidate[1] == ':'))
            return false;

        var rawParts = candidate.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var parts = new System.Collections.Generic.List<string>(rawParts.Length);
        foreach (var part in rawParts)
        {
            if (part == ".")
                continue;
            if (part == ".." || part.Contains(':'))
                return false;
            parts.Add(part);
        }

        if (parts.Count == 0)
            return allowEmpty;

        normalized = string.Join("/", parts);
        return true;
    }

    public static bool ContainsControlChars(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsControl(ch))
                return true;
        }

        return false;
    }
}
