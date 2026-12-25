using BUtil.Core.FileSystem;
using BUtil.Core.Logs;
using BUtil.Core.Misc;
using BUtil.Interop.Logs;
using System.Reflection;

namespace BUtil.Tests.Logs;

[TestClass]
public class LogHardeningTests
{
    [TestMethod]
    public void FileLog_Close_WhenRenameFails_DetachesWriterAndReleasesFileHandle()
    {
        var taskName = "log-hardening-" + Guid.NewGuid().ToString("N");
        var log = new FileLog(taskName);
        log.Open();
        log.WriteLine(LoggingEvent.Debug, "before-failure");

        var dateTime = ReadPrivateField<DateTime>(log, "_dateTime");
        var sourceFile = ReadPrivateField<string>(log, "_fileName");
        var occupiedTarget = LogService.GetFileName(taskName, dateTime, isSuccess: true);
        File.WriteAllText(occupiedTarget, "occupied");

        try
        {
            _ = ExpectThrows<LogException>(() => log.Close(true));

            // After failed close, logger must be detached and safe to call again.
            log.WriteLine(LoggingEvent.Error, "must-not-throw");
            log.Close(false);

            // Writer must be closed even when rename fails.
            File.Delete(sourceFile);
            Assert.IsFalse(File.Exists(sourceFile));
        }
        finally
        {
            if (File.Exists(sourceFile))
                File.Delete(sourceFile);
            if (File.Exists(occupiedTarget))
                File.Delete(occupiedTarget);
        }
    }

    [TestMethod]
    public void FileLog_WriteLine_SanitizesNewlinesSoMessagesCannotForgeLogLines()
    {
        var taskName = "log-sanitize-" + Guid.NewGuid().ToString("N");
        var log = new FileLog(taskName);
        log.Open();
        log.WriteLine(LoggingEvent.Debug, "remote-file\n⛔ERROR forged-line\rsecond");
        log.Close(true);

        try
        {
            var lines = File.ReadAllLines(log.LogFilename);
            Assert.IsFalse(lines.Any(line => line.Contains("forged-line", StringComparison.Ordinal) && line.StartsWith("⛔ERROR", StringComparison.Ordinal)));
            Assert.IsTrue(lines.Any(line => line.Contains("remote-file", StringComparison.Ordinal) && line.Contains("forged-line", StringComparison.Ordinal)));
        }
        finally
        {
            LogService.DeleteLogs(taskName);
        }
    }

    [TestMethod]
    public void LogService_RejectsTaskNamesThatAreNotValidFileNames()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => LogService.GetTaskLogsFolder("../escape"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => LogService.DeleteLogs("a/b"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => LogService.MoveLogs("ok-name", ".."));
    }

    [TestMethod]
    public void LogSanitizer_RedactsForbiddenSecret()
    {
        Assert.AreEqual("token *** done", LogSanitizer.Redact("token s3cret done", "s3cret"));
        Assert.AreEqual("plain", LogSanitizer.Redact("plain", string.Empty));
    }

    [TestMethod]
    public void ExceptionHelper_ToLogString_UsesTypeAndMessageWithoutStackTrace()
    {
        var exception = new InvalidOperationException("https://user:pass@example.test/path?sig=abc Authorization: Bearer secret");
        var logged = ExceptionHelper.ToLogString(exception);

        StringAssert.Contains(logged, "InvalidOperationException");
        StringAssert.Contains(logged, "https://***:***@example.test/path?[query]");
        Assert.IsFalse(logged.Contains("Bearer secret", StringComparison.Ordinal));
        Assert.IsFalse(logged.Contains("   at ", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BugReportFile_IsStoredInPrivateUserDataFolder()
    {
        Assert.AreEqual(
            Path.Combine(Directories.UserDataFolder, "BUtil BUG report.txt"),
            Files.BugReportFile);
        Assert.IsFalse(Files.BugReportFile.Contains("Desktop", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public void PrivateStorage_OnUnix_CreatesOwnerOnlyDirectoryAndFile()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Unix file modes are not available on Windows.");
            return;
        }

        var folder = Path.Combine(Path.GetTempPath(), "butil-private-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(folder, "secret.txt");
        try
        {
            PrivateStorage.EnsurePrivateDirectory(folder);
            PrivateStorage.WriteAllText(file, "secret");

            Assert.AreEqual(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(folder));
            Assert.AreEqual(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(file));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    [TestMethod]
    public void MemoryLog_ConcurrentWrites_PreservesAllEntries()
    {
        var log = new MemoryLog();
        const int writesCount = 4096;

        Parallel.For(0, writesCount, i => log.WriteLine(LoggingEvent.Debug, $"message-{i}"));

        var lines = log
            .ToString()
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Where(x => x.StartsWith("Debug ", StringComparison.Ordinal))
            .ToArray();

        Assert.AreEqual(writesCount, lines.Length);
    }

    private static T ReadPrivateField<T>(object instance, string fieldName)
    {
        var field = instance
            .GetType()
            .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(field, $"Missing private field '{fieldName}'.");
        var value = field.GetValue(instance);
        Assert.IsNotNull(value, $"Field '{fieldName}' is null.");
        return (T)value;
    }

    private static TException ExpectThrows<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            Assert.Fail("Exception expected.");
        }
        catch (TException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("Exception expected.");
    }
}
