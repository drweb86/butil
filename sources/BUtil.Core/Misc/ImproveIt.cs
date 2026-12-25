
using BUtil.Core.FileSystem;
using BUtil.Core.Localization;
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BUtil.Core.Misc;

public static class ImproveIt
{
    static ImproveIt()
    {
        AppDomain.CurrentDomain.UnhandledException +=
            new UnhandledExceptionEventHandler(
                UnhandledException);
    }

    public static void ProcessUnhandledException(Exception exception)
    {
        try
        {
            var userMessage = string.Format(Resources.ImproveIt_Message, Files.BugReportFile);

            StringBuilder builder = new();
            builder.AppendLine(userMessage);
            builder.AppendLine();
            builder.AppendLine("BUtil " + CopyrightInfo.Version + " - Bug report (" + DateTime.Now.ToString("g", CultureInfo.InvariantCulture) + ")");
            builder.AppendLine("Please report about it here: ");
            builder.AppendLine(ApplicationLinks.HomePage);
            builder.AppendLine(ExceptionHelper.ToString(exception));
            builder.AppendLine(exception.StackTrace);
            builder.AppendLine(exception.Source);

            Exception? inner = exception.InnerException;
            if (inner != null)
            {
                builder.AppendLine(inner.Message);
                builder.AppendLine(inner.StackTrace);
                builder.AppendLine(inner.Source);
            }
            if (exception is AggregateException aggregateException)
            {
                foreach (var innerException in aggregateException.InnerExceptions)
                {
                    builder.AppendLine(innerException.Message);
                    builder.AppendLine(innerException.StackTrace);
                    builder.AppendLine(innerException.Source);
                }
            }

            PrivateStorage.EnsurePrivateDirectory(Directories.UserDataFolder);
            var existing = File.Exists(Files.BugReportFile) ? File.ReadAllText(Files.BugReportFile) : string.Empty;
            PrivateStorage.WriteAllText(Files.BugReportFile, existing + builder.ToString());

            try
            {
                ProcessHelper.ShellExecute(Files.BugReportFile);
            }
            catch
            {
                // Best-effort: the process is already terminating.
            }
        }
        finally
        {
            Environment.Exit(-1);
        }
    }

    private static void UnhandledException(object sender, UnhandledExceptionEventArgs exception)
    {
        ProcessUnhandledException((Exception)exception.ExceptionObject);
    }
}
