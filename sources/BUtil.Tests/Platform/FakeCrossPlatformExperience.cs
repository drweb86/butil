using BUtil.Core;
using BUtil.Interop.Logs;
using BUtil.Core.FileSystem;
using BUtil.Core.Misc;
using BUtil.Core.Options;
using BUtil.Core.Services;
using System.IO;

namespace BUtil.Tests.Platform;

/// <summary>
/// Minimal <see cref="CrossPlatformExperience"/> for unit tests (no BUtil.Windows / BUtil.Linux).
/// </summary>
internal sealed class FakeCrossPlatformExperience : CrossPlatformExperience
{
    public static readonly FakeCrossPlatformExperience Instance = new();

    private FakeCrossPlatformExperience()
    {
    }

    public override int MinimumListenerPort => 1024;

    public override ISecretService SecretService { get; } = new FakeSecretService();

    public override ISessionService SessionService { get; } = new FakeSessionService();

    public override ISupportManager SupportManager { get; } = new FakeSupportManager();

    public override IFolderService GetFolderService() => FakeFolderService.Instance;

    public override IFilePermissionsService FilePermissionsService { get; } = new FakeFilePermissionsService();

    public override void RegisterPlatformStorages() { /* SMB/CIFS not supported in tests */ }

    public override void RegisterPlatformTasks() { /* tasks run via direct project references in tests */ }

    public override ITaskSchedulerService GetTaskSchedulerService() => FakeTaskSchedulerService.Instance;

    public override ITaskShortcutService GetTaskShortcutService() => StubTaskShortcutService.Instance;

    public override IUiService UiService { get; } = new FakeUiService();

    public override IOsSleepPreventionService OsSleepPreventionService { get; } = new FakeOsSleepPreventionService();

    private sealed class FakeSecretService : SecretServiceBase
    {
        protected override byte[] ProtectBytes(byte[] plainBytes) => plainBytes;

        protected override byte[] UnprotectBytes(byte[] encryptedBytes) => encryptedBytes;
    }

    private sealed class FakeSessionService : ISessionService
    {
        public void DoTask(PowerTask task)
        {
        }
    }

    private sealed class FakeSupportManager : ISupportManager
    {
        public string ScriptEngineName => "none";

        public bool CanLaunchScripts => false;

        public bool CanOpenLink => false;
        public bool SupportsSmileIcons => false;

        public bool LaunchScript(ILog log, string script, string forbiddenForLogs) => false;

        public void LaunchTasksAppOrExit()
        {
        }

        public void UpdateInstallationFolder()
        {
        }

        public void OpenLink(string url)
        {
        }

        public string GetConsoleCommandLineForTask(string taskName) =>
            FormatConsoleCommand(QuoteArgument($"{TasksAppArguments.RunTask}={taskName}"));

        public string GetConsoleCommandLineForEncrypt(string inputFile, string password) =>
            FormatConsoleCommand("encrypt", QuoteArgument(inputFile), QuoteArgument(password));

        public string GetConsoleCommandLineForDecrypt(string inputFile, string password) =>
            FormatConsoleCommand("decrypt", QuoteArgument(inputFile), QuoteArgument(password));

        public string GetConsoleCommandLineForCompress(string inputFile) =>
            FormatConsoleCommand("encode", QuoteArgument(inputFile));

        public string GetConsoleCommandLineForDecompress(string inputFile) =>
            FormatConsoleCommand("decode", QuoteArgument(inputFile));

        private static string FormatConsoleCommand(params string[] arguments) =>
            string.Join(" ", [QuoteArgument("butilc"), .. arguments]);

        private static string QuoteArgument(string value) =>
            "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    private sealed class FakeFilePermissionsService : IFilePermissionsService
    {
        public bool TryCreateExclusiveDirectory(string path)
        {
            if (Directory.Exists(path) || File.Exists(path))
                return false;

            Directory.CreateDirectory(path);
            return true;
        }

        public void RestrictDirectoryOwnerOnly(string path)
        {
            if (OperatingSystem.IsWindows())
                return;

            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        public void WriteAllTextOwnerOnly(string path, string content)
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };

            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            using (var stream = new FileStream(path, options))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(content);
            }

            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private sealed class FakeFolderService : IFolderService
    {
        public static readonly FakeFolderService Instance = new();

        public IEnumerable<string> GetDefaultBackupFolders() => [];

        public string GetDefaultSynchronizationFolder() => string.Empty;

        public string GetDefaultMediaImportFolder() => string.Empty;

        public string GetStorageItemExcludePatternHelp() => string.Empty;

        public void OpenFileInShell(string file)
        {
        }

        public void OpenFolderInShell(string folder)
        {
        }
    }

    private sealed class FakeTaskSchedulerService : ITaskSchedulerService
    {
        public static readonly FakeTaskSchedulerService Instance = new();

        public ScheduleInfo GetSchedule(string taskName) => new();

        public void Schedule(string taskName, ScheduleInfo scheduleInfo)
        {
        }

        public void Unschedule(string taskName)
        {
        }
    }

    private sealed class FakeUiService : IUiService
    {
        public bool CanExtendClientAreaToDecorationsHint => false;

        public void Blink()
        {
        }
    }

    private sealed class FakeOsSleepPreventionService : IOsSleepPreventionService
    {
        public void PreventSleep()
        {
        }

        public void StopPreventSleep()
        {
        }
    }
}
