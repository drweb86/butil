using BUtil.Core.State;
using BUtil.Interop.Tasks;
using BUtil.Tasks.Common.Storage;

namespace BUtil.Tests.Tasks.IncrementalBackup;

[TestClass]
public class IntegrityVerificationScriptWriterTests
{
    [TestMethod]
    public void BuildScripts_IncludeStoredFilesAndCurrentLaunchInstructions()
    {
        var state = new IncrementalBackupState();
        var changes = new SourceItemChanges(
            new SourceItemV2(),
            [],
            [],
            [
                new StorageFile
                {
                    StorageRelativeFileName = "2026-12-25-T-12-00-00/file.aes256v1",
                    StorageFileNameSize = 80,
                    StorageIntegrityMethodInfo = "abcd",
                }
            ]);
        state.VersionStates.Add(new VersionState(DateTime.UtcNow, [changes]));

        var stateFile = new StorageFile
        {
            StorageRelativeFileName = "State.brotli.aes256v1",
            StorageFileNameSize = 120,
            StorageIntegrityMethodInfo = "ffff",
        };

        var powershell = IntegrityVerificationScriptWriter.BuildPowershellScript(state, stateFile);
        var shell = IntegrityVerificationScriptWriter.BuildShellScript(state, stateFile);

        StringAssert.Contains(powershell, "[FileInfo]::new(\"2026-12-25-T-12-00-00/file.aes256v1\", 80, \"abcd\")");
        StringAssert.Contains(powershell, "[FileInfo]::new(\"State.brotli.aes256v1\", 120, \"ffff\")");
        StringAssert.Contains(powershell, "ExecutionPolicy Bypass");
        Assert.IsFalse(powershell.Contains("Set-ExecutionPolicy -ExecutionPolicy Unrestricted"));
        StringAssert.Contains(shell, "check_file '2026-12-25-T-12-00-00/file.aes256v1' 80 'abcd'");
        StringAssert.Contains(shell, "check_file 'State.brotli.aes256v1' 120 'ffff'");
        StringAssert.Contains(shell, "sha512sum");
        Assert.IsTrue(shell.StartsWith("#!/usr/bin/env bash"));
    }

    [TestMethod]
    public void GeneratedScripts_ReportGoodFiles()
    {
        using var dir = new TempDir();
        var blob = Path.Combine(dir.Path, "blob.bin");
        File.WriteAllBytes(blob, [1, 2, 3, 4]);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA512.HashData(File.ReadAllBytes(blob))).ToLowerInvariant();

        var state = new IncrementalBackupState();
        var changes = new SourceItemChanges(
            new SourceItemV2(),
            [],
            [],
            [
                new StorageFile
                {
                    StorageRelativeFileName = "blob.bin",
                    StorageFileNameSize = 4,
                    StorageIntegrityMethodInfo = hash,
                }
            ]);
        state.VersionStates.Add(new VersionState(DateTime.UtcNow, [changes]));
        var stateFile = new StorageFile
        {
            StorageRelativeFileName = "blob.bin",
            StorageFileNameSize = 4,
            StorageIntegrityMethodInfo = hash,
        };

        var powershell = IntegrityVerificationScriptWriter.BuildPowershellScript(state, stateFile)
            .Replace("\r\npause", string.Empty, StringComparison.Ordinal);
        var shell = IntegrityVerificationScriptWriter.BuildShellScript(state, stateFile);
        var powershellPath = Path.Combine(dir.Path, "check.ps1");
        var shellPath = Path.Combine(dir.Path, "check.sh");
        File.WriteAllText(powershellPath, powershell);
        File.WriteAllText(shellPath, shell.Replace("\r\n", "\n"));

        var powershellResult = Run("powershell", $"-NoProfile -ExecutionPolicy Bypass -File \"{powershellPath}\"", dir.Path);
        StringAssert.Contains(powershellResult.Output, "[Good] blob.bin");
        StringAssert.Contains(powershellResult.Output, "Backup is good");
        Assert.AreEqual(0, powershellResult.ExitCode, powershellResult.Output + powershellResult.Error);

        var bash = FindBash();
        if (bash == null)
            return;

        var shellResult = Run(bash, $"\"{shellPath}\"", dir.Path);
        StringAssert.Contains(shellResult.Output, "[Good] blob.bin");
        StringAssert.Contains(shellResult.Output, "Backup is good");
        Assert.AreEqual(0, shellResult.ExitCode, shellResult.Output + shellResult.Error);
    }

    private static string? FindBash()
    {
        if (!OperatingSystem.IsWindows())
            return "bash";

        foreach (var candidate in new[]
        {
            @"C:\Program Files\Git\bin\bash.exe",
            @"C:\Program Files\Git\usr\bin\bash.exe",
        })
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static (int ExitCode, string Output, string Error) Run(string fileName, string arguments, string workingDirectory)
    {
        var start = new System.Diagnostics.ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException(fileName);
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, error);
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "butil-verify-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, true);
        }
    }
}
