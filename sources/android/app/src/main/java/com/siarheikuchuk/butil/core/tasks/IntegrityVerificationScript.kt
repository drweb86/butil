package com.siarheikuchuk.butil.core.tasks

import com.siarheikuchuk.butil.core.storage.Storage
import java.io.File

object IntegrityVerificationScript {
    const val FALLBACK_POWERSHELL_FILE_NAME = "Integrity verification script.ps1"
    const val FALLBACK_SHELL_FILE_NAME = "Integrity verification script.sh"

    fun write(
        storage: Storage,
        state: BackupState,
        stateFile: BackupStorageFile,
        directory: File,
        powershellFileName: String,
        shellFileName: String,
    ) {
        val compatibilityStateFile = readCompatibilityStateFile(storage, directory)
        uploadWithFallback(
            storage,
            directory,
            powershellFileName.ifBlank { FALLBACK_POWERSHELL_FILE_NAME },
            FALLBACK_POWERSHELL_FILE_NAME,
            buildPowershell(state, stateFile, compatibilityStateFile),
        )
        uploadWithFallback(
            storage,
            directory,
            shellFileName.ifBlank { FALLBACK_SHELL_FILE_NAME },
            FALLBACK_SHELL_FILE_NAME,
            buildShell(state, stateFile, compatibilityStateFile),
        )
    }

    fun buildPowershell(state: BackupState, stateFile: BackupStorageFile, compatibilityStateFile: BackupStorageFile? = null): String {
        val lines = collectFiles(state, stateFile, compatibilityStateFile).joinToString("\n") { file ->
            val relative = file.storageRelativeFileName
            "[void]\$fileInfos.Add([FileInfo]::new(\"${escapePowershell(relative)}\", ${file.storageFileNameSize}, \"${escapePowershell(file.storageIntegrityMethodInfo)}\"))"
        }
        return (SCRIPT_PREFIX + lines + SCRIPT_SUFFIX).replace("\n", "\r\n")
    }

    fun buildShell(state: BackupState, stateFile: BackupStorageFile, compatibilityStateFile: BackupStorageFile? = null): String {
        val checks = collectFiles(state, stateFile, compatibilityStateFile).joinToString("\n") { file ->
            val relative = file.storageRelativeFileName
            "check_file ${quoteShell(relative)} ${file.storageFileNameSize} ${quoteShell(file.storageIntegrityMethodInfo)}"
        }
        return (SHELL_PREFIX + checks + SHELL_SUFFIX).replace("\r\n", "\n")
    }

    private fun collectFiles(
        state: BackupState,
        stateFile: BackupStorageFile,
        compatibilityStateFile: BackupStorageFile?,
    ): List<BackupStorageFile> {
        val storageFiles = state.versions
            .flatMap { version -> version.changes }
            .flatMap { change -> change.updatedFiles + change.createdFiles }
            .toMutableList()
        storageFiles += stateFile
        if (compatibilityStateFile != null) storageFiles += compatibilityStateFile
        return storageFiles.distinctBy { it.storageRelativeFileName }
    }

    private fun readCompatibilityStateFile(storage: Storage, directory: File): BackupStorageFile? {
        if (!storage.exists(BackupNames.STATE_FILE)) return null
        val local = File(directory, "compatibility-state")
        storage.download(BackupNames.STATE_FILE).use { input -> local.outputStream().use { output -> input.copyTo(output) } }
        return BackupStorageFile(
            file = BackupFileState(BackupNames.STATE_FILE, 0, local.length(), ""),
            storageRelativeFileName = BackupNames.STATE_FILE,
            storageFileNameSize = local.length(),
            storageIntegrityMethodInfo = FileHash.sha512(local),
        )
    }

    private fun uploadWithFallback(
        storage: Storage,
        directory: File,
        preferred: String,
        fallback: String,
        content: String,
    ) {
        try {
            upload(storage, directory, preferred, content)
        } catch (error: Exception) {
            if (preferred == fallback) throw error
            upload(storage, directory, fallback, content)
        }
    }

    private fun upload(storage: Storage, directory: File, fileName: String, content: String) {
        val file = File(directory, fileName)
        try {
            file.writeText(content)
            storage.upload(fileName, file.length()) { file.inputStream() }
        } finally {
            file.delete()
        }
    }

    private fun escapePowershell(value: String): String =
        value.replace("`", "``").replace("\"", "`\"")

    private fun quoteShell(value: String): String =
        "'" + value.replace("'", "'\\''") + "'"

    private const val SCRIPT_PREFIX = """<#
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
    [string]${'$'}RelativeFileName
    [long]${'$'}Size
    [string]${'$'}SHA512

    FileInfo([string]${'$'}RelativeFileName, [long]${'$'}Size, [string]${'$'}SHA512) {
        ${'$'}this.RelativeFileName = ${'$'}RelativeFileName
        ${'$'}this.Size = ${'$'}Size
        ${'$'}this.SHA512 = ${'$'}SHA512
    }
}

function Write-Error(${'$'}message) {
    [Console]::ForegroundColor = 'red'
    [Console]::Error.WriteLine(${'$'}message)
    [Console]::ResetColor()
}

if (${'$'}PSScriptRoot) {
    Set-Location -LiteralPath ${'$'}PSScriptRoot
}

${'$'}fileInfos = New-Object System.Collections.ArrayList
"""

    private const val SCRIPT_SUFFIX = """

Write-Host "Verification by SHA512 and size:"

${'$'}isBackupValid = ${'$'}true;

ForEach (${'$'}fileInfo in ${'$'}fileInfos)
{
    if (-not (Test-Path -LiteralPath ${'$'}fileInfo.RelativeFileName))
    {
        Write-Error "[Broken] ${'$'}(${'$'}fileInfo.RelativeFileName)"
        ${'$'}isBackupValid = ${'$'}false;
        continue
    }

    ${'$'}isSha512Valid = (Get-FileHash -LiteralPath ${'$'}fileInfo.RelativeFileName -Algorithm SHA512).Hash -eq ${'$'}fileInfo.SHA512
    ${'$'}isSizeValid = (Get-Item -LiteralPath ${'$'}fileInfo.RelativeFileName).Length -eq ${'$'}fileInfo.Size

    if ( ${'$'}isSha512Valid -And ${'$'}isSizeValid )
    {
        Write-Host "[Good] ${'$'}(${'$'}fileInfo.RelativeFileName)" -ForegroundColor green
    }
    else
    {
        Write-Error "[Broken] ${'$'}(${'$'}fileInfo.RelativeFileName)"
        ${'$'}isBackupValid = ${'$'}false;
    }
}

if ( ${'$'}isBackupValid )
{
    Write-Host "Backup is good" -ForegroundColor green
}
else
{
    Write-Error "Backup is broken"
}

pause"""

    private const val SHELL_PREFIX = """#!/usr/bin/env bash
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
cd "${'$'}(dirname "${'$'}0")" || exit 1

is_backup_valid=1

file_size() {
    stat -c%s "${'$'}1"
}

file_sha512() {
    sha512sum "${'$'}1" | awk '{print tolower(${'$'}1)}'
}

check_file() {
    local relative="${'$'}1"
    local expected_size="${'$'}2"
    local expected_hash="${'$'}3"
    local actual_size
    local actual_hash

    if [ ! -f "${'$'}relative" ]; then
        printf '[Broken] %s\n' "${'$'}relative" >&2
        is_backup_valid=0
        return
    fi

    actual_size=${'$'}(file_size "${'$'}relative")
    actual_hash=${'$'}(file_sha512 "${'$'}relative")
    expected_hash=${'$'}(printf '%s' "${'$'}expected_hash" | awk '{print tolower(${'$'}0)}')

    if [ "${'$'}actual_size" = "${'$'}expected_size" ] && [ "${'$'}actual_hash" = "${'$'}expected_hash" ]; then
        printf '[Good] %s\n' "${'$'}relative"
    else
        printf '[Broken] %s\n' "${'$'}relative" >&2
        is_backup_valid=0
    fi
}

printf 'Verification by SHA512 and size:\n'

"""

    private const val SHELL_SUFFIX = """

if [ "${'$'}is_backup_valid" -eq 1 ]; then
    printf 'Backup is good\n'
    exit 0
fi

printf 'Backup is broken\n' >&2
exit 1
"""
}
