using System.Globalization;
using System.IO;
using System.Text;

namespace BUtil.Core.FileSystem;

public static class FileNameValidator
{
    public static bool IsValid(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        if (name == "." || name.Contains("..") || name.Contains('/') || name.Contains('\\'))
            return false;

        for (var i = 0; i < name.Length;)
        {
            if (!Rune.TryGetRuneAt(name, i, out var rune) || !IsAllowedRune(rune))
                return false;
            i += rune.Utf16SequenceLength;
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;

        if (name.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return false;

        return true;
    }

    private static bool IsAllowedRune(Rune rune)
    {
        if (rune.Value is ' ' or '.' or '_' or '-' or '(' or ')')
            return true;

        if (Rune.IsLetter(rune) || Rune.IsDigit(rune))
            return true;

        var category = Rune.GetUnicodeCategory(rune);
        return category is
            UnicodeCategory.NonSpacingMark or
            UnicodeCategory.SpacingCombiningMark or
            UnicodeCategory.EnclosingMark;
    }
}
