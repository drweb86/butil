using System.IO;
using System.Linq;

namespace BUtil.Core.FileSystem;

public static class FileNameValidator
{
    public static bool IsValid(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        if (name.Contains("..") || name.Contains('/') || name.Contains('\\'))
            return false;

        if (name.Any(char.IsControl))
            return false;

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;

        if (name.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return false;

        return true;
    }
}
