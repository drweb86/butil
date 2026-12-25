using System.Text;
using System.Text.RegularExpressions;

namespace BUtil.Interop.Logs;

public static class LogSanitizer
{
    private static readonly Regex UrlUserInfo = new(
        @"://[^/\s]+:[^/\s]+@",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex UrlQuery = new(
        @"(https?://[^\s?]+)\?[^\s]*",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AuthorizationHeader = new(
        @"(?i)(Authorization\s*[:=]\s*)(\S+)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex BearerToken = new(
        @"(?i)(Bearer\s+)(\S+)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static string Sanitize(string? message)
    {
        if (string.IsNullOrEmpty(message))
            return message ?? string.Empty;

        var builder = new StringBuilder(message.Length);
        foreach (var ch in message)
        {
            if (ch is '\r' or '\n' || (char.IsControl(ch) && ch != '\t'))
                builder.Append(' ');
            else
                builder.Append(ch);
        }

        return builder.ToString();
    }

    public static string Redact(string? text, string? forbidden)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? string.Empty;
        if (string.IsNullOrEmpty(forbidden))
            return text;

        return text.Replace(forbidden, "***", StringComparison.Ordinal);
    }

    public static string SanitizeExceptionMessage(string? message)
    {
        var sanitized = Sanitize(message);
        sanitized = UrlUserInfo.Replace(sanitized, "://***:***@");
        sanitized = UrlQuery.Replace(sanitized, "$1?[query]");
        sanitized = AuthorizationHeader.Replace(sanitized, "$1***");
        sanitized = BearerToken.Replace(sanitized, "$1***");
        return sanitized;
    }
}
