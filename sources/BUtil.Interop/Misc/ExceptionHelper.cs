using BUtil.Interop.Logs;
using System;
using System.Text;

namespace BUtil.Core.Misc;

public static class ExceptionHelper
{
    public static string ToString(Exception ex)
    {
        var builder = new StringBuilder();
        builder.Append(LogSanitizer.SanitizeExceptionMessage(ex.Message));

        int depth = 5;
        Exception? innerException;

        do
        {
            depth--;
            innerException = ex.InnerException;
            if (innerException == null)
                break;

            builder.AppendLine();
            builder.Append(LogSanitizer.SanitizeExceptionMessage(innerException.Message));
        }
        while (depth > 0);

        return builder.ToString();
    }

    public static string ToLogString(Exception ex)
    {
        var builder = new StringBuilder();
        AppendException(builder, ex);

        int depth = 5;
        Exception? innerException = ex.InnerException;
        while (innerException != null && depth > 0)
        {
            depth--;
            builder.Append(" -> ");
            AppendException(builder, innerException);
            innerException = innerException.InnerException;
        }

        return builder.ToString();
    }

    private static void AppendException(StringBuilder builder, Exception ex)
    {
        builder.Append(ex.GetType().Name);
        builder.Append(": ");
        builder.Append(LogSanitizer.SanitizeExceptionMessage(ex.Message));
    }
}
