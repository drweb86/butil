using BUtil.Core.Misc;
using BUtil.Core.State;
using BUtil.Core.Storages;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BUtil.Tasks.Common.Storage;

internal static class IntegrityVerificationScriptWriter
{
    private const string FallbackPowershellFileName = "Integrity verification script.ps1";
    private const string FallbackShellFileName = "Integrity verification script.sh";

    public static void WriteAndUploadScripts(
        IStorage storage,
        string tempFolder,
        IncrementalBackupState state,
        StorageFile stateFile,
        Action<string> logDebug)
    {
        var compatibilityStateFile = ReadCompatibilityStateFile(storage, tempFolder);
        WriteAndUpload(
            storage,
            tempFolder,
            BuildPowershellScript(state, stateFile, compatibilityStateFile),
            BUtil.Core.Localization.Resources.File_IntegrityVerificationScript_Ps1,
            FallbackPowershellFileName,
            logDebug);
        WriteAndUpload(
            storage,
            tempFolder,
            BuildShellScript(state, stateFile, compatibilityStateFile),
            BUtil.Core.Localization.Resources.File_IntegrityVerificationScript_Sh1,
            FallbackShellFileName,
            logDebug);
    }

    public static string BuildPowershellScript(IncrementalBackupState state, StorageFile stateFile, StorageFile? compatibilityStateFile = null)
    {
        var files = CollectStorageFiles(state, stateFile, compatibilityStateFile);
        var lines = files
            .Select(x => $@"[void]$fileInfos.Add([FileInfo]::new(""{EscapePowershell(x.StorageRelativeFileName)}"", {x.StorageFileNameSize}, ""{EscapePowershell(x.StorageIntegrityMethodInfo)}""))")
            .ToList();
        var lineContent = string.Join("\r\n", lines);

        var scriptPrefix = """
<#
This script checks that every backup file still has the expected size and SHA-512 hash.

Keep this script in the backup storage folder, next to the version folders and the state file.
The script switches to its own folder before checking files, so you can start it from anywhere.

Windows, easiest way:
1. Open the storage folder in File Explorer.
2. Click the address bar, type powershell, and press Enter.
3. Run:
   powershell -ExecutionPolicy Bypass -File ".\Integrity verification script.ps1"
   If the file name is localized, use that .ps1 name instead.

If Windows says running scripts is disabled, the command above still works for this one run.
You do not need Administrator rights, and you do not need to change the system execution policy.

If File Explorer shows Run with PowerShell, you can also right-click the script and choose that.

On a Linux server, use the matching .sh script in the same folder:
   bash "./Integrity verification script.sh"
#>

class FileInfo {
    [string]$RelativeFileName
    [long]$Size
    [string]$SHA512

    FileInfo([string]$RelativeFileName, [long]$Size, [string]$SHA512) {
        $this.RelativeFileName = $RelativeFileName
        $this.Size = $Size
        $this.SHA512 = $SHA512
    }
}

function Write-Error($message) {
    [Console]::ForegroundColor = 'red'
    [Console]::Error.WriteLine($message)
    [Console]::ResetColor()
}

if ($PSScriptRoot) {
    Set-Location -LiteralPath $PSScriptRoot
}

$fileInfos = New-Object System.Collections.ArrayList

""";

        return scriptPrefix.Replace("\n", "\r\n") +
            lineContent +
            """

Write-Host "Verification by SHA512 and size:"

$isBackupValid = $true;

ForEach ($fileInfo in $fileInfos)
{
    if (-not (Test-Path -LiteralPath $fileInfo.RelativeFileName))
    {
        Write-Error "[Broken] $($fileInfo.RelativeFileName)"
        $isBackupValid = $false;
        continue
    }

    $isSha512Valid = (Get-FileHash -LiteralPath $fileInfo.RelativeFileName -Algorithm SHA512).Hash -eq $fileInfo.SHA512
    $isSizeValid = (Get-Item -LiteralPath $fileInfo.RelativeFileName).Length -eq $fileInfo.Size

    if ( $isSha512Valid -And $isSizeValid )
    {
        Write-Host "[Good] $($fileInfo.RelativeFileName)" -ForegroundColor green
    }
    else
    {
        Write-Error "[Broken] $($fileInfo.RelativeFileName)"
        $isBackupValid = $false;
    }
}

if ( $isBackupValid )
{
    Write-Host "Backup is good" -ForegroundColor green
}
else
{
    Write-Error "Backup is broken"
}

pause
""".Replace("\n", "\r\n");
    }

    public static string BuildShellScript(IncrementalBackupState state, StorageFile stateFile, StorageFile? compatibilityStateFile = null)
    {
        var files = CollectStorageFiles(state, stateFile, compatibilityStateFile);
        var builder = new StringBuilder();
        builder.Append("""
#!/usr/bin/env bash
# This script checks that every backup file still has the expected size and SHA-512 hash.
#
# Keep this script in the backup storage folder, next to the version folders and the state file.
# The script switches to its own folder before checking files, so you can start it from anywhere.
#
# Linux server, easiest way:
# 1. Open a terminal or SSH session.
# 2. Run:
#      bash "./Integrity verification script.sh"
#    If the file name is localized, use that .sh name instead.
#
# The script does not need execute permission when started with bash.
# It needs bash, stat, and sha512sum. sha512sum is included with standard Linux systems.
#
# On Windows, use the matching .ps1 script in the same folder.

set -u
cd "$(dirname "$0")" || exit 1

is_backup_valid=1

file_size() {
    stat -c%s "$1"
}

file_sha512() {
    sha512sum "$1" | awk '{print tolower($1)}'
}

check_file() {
    local relative="$1"
    local expected_size="$2"
    local expected_hash="$3"
    local actual_size
    local actual_hash

    if [ ! -f "$relative" ]; then
        printf '[Broken] %s\n' "$relative" >&2
        is_backup_valid=0
        return
    fi

    actual_size=$(file_size "$relative")
    actual_hash=$(file_sha512 "$relative")
    expected_hash=$(printf '%s' "$expected_hash" | awk '{print tolower($0)}')

    if [ "$actual_size" = "$expected_size" ] && [ "$actual_hash" = "$expected_hash" ]; then
        printf '[Good] %s\n' "$relative"
    else
        printf '[Broken] %s\n' "$relative" >&2
        is_backup_valid=0
    fi
}

printf 'Verification by SHA512 and size:\n'

""");

        foreach (var file in files)
        {
            builder.Append("check_file ");
            builder.Append(QuoteShell(file.StorageRelativeFileName));
            builder.Append(' ');
            builder.Append(file.StorageFileNameSize);
            builder.Append(' ');
            builder.Append(QuoteShell(file.StorageIntegrityMethodInfo));
            builder.Append('\n');
        }

        builder.Append("""

if [ "$is_backup_valid" -eq 1 ]; then
    printf 'Backup is good\n'
    exit 0
fi

printf 'Backup is broken\n' >&2
exit 1
""");
        return builder.ToString().Replace("\r\n", "\n");
    }

    private static StorageFile? ReadCompatibilityStateFile(IStorage storage, string tempFolder)
    {
        if (!storage.Exists(IncrementalBackupModelConstants.BrotliAes256V1StateFile))
            return null;

        var local = Path.Combine(tempFolder, "compatibility-state");
        storage.Download(IncrementalBackupModelConstants.BrotliAes256V1StateFile, local);
        using var stream = File.OpenRead(local);
        return new StorageFile
        {
            StorageRelativeFileName = IncrementalBackupModelConstants.BrotliAes256V1StateFile,
            StorageFileNameSize = new FileInfo(local).Length,
            StorageIntegrityMethodInfo = Convert.ToHexString(SHA512.HashData(stream)).ToLowerInvariant(),
        };
    }

    private static List<StorageFile> CollectStorageFiles(IncrementalBackupState state, StorageFile stateFile, StorageFile? compatibilityStateFile)
    {
        var storageFiles = state.VersionStates
            .SelectMany(x => x.SourceItemChanges)
            .SelectMany(x =>
            {
                var items = new List<StorageFile>();
                items.AddRange(x.UpdatedFiles);
                items.AddRange(x.CreatedFiles);
                return items;
            })
            .ToList();
        storageFiles.Add(stateFile ?? throw new ArgumentNullException(nameof(stateFile)));
        if (compatibilityStateFile != null)
            storageFiles.Add(compatibilityStateFile);

        return storageFiles
            .GroupBy(x => x.StorageRelativeFileName)
            .Select(x => x.First())
            .ToList();
    }

    private static void WriteAndUpload(
        IStorage storage,
        string tempFolder,
        string scriptContent,
        string localizedFileName,
        string fallbackFileName,
        Action<string> logDebug)
    {
        try
        {
            WriteAndUploadFile(storage, tempFolder, scriptContent, localizedFileName);
            return;
        }
        catch (Exception ex) when (!string.Equals(localizedFileName, fallbackFileName, StringComparison.Ordinal))
        {
            logDebug($"Cannot save integrity verification script as \"{localizedFileName}\". Retrying as \"{fallbackFileName}\": {ex.Message}");
        }

        WriteAndUploadFile(storage, tempFolder, scriptContent, fallbackFileName);
    }

    private static void WriteAndUploadFile(IStorage storage, string tempFolder, string scriptContent, string fileName)
    {
        var scriptFile = Path.Combine(tempFolder, fileName);
        try
        {
            File.WriteAllText(scriptFile, scriptContent);
            _ = storage.Upload(scriptFile, fileName) ?? throw new Exception("Cannot save integrity verification scripts!");
        }
        finally
        {
            if (File.Exists(scriptFile))
                File.Delete(scriptFile);
        }
    }

    private static string EscapePowershell(string value) =>
        (value ?? string.Empty).Replace("`", "``").Replace("\"", "`\"");

    private static string QuoteShell(string value) =>
        "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
}
