package com.siarheikuchuk.butil.core.tasks

import org.junit.Assert.assertTrue
import org.junit.Test

class IntegrityVerificationScriptTest {
    @Test
    fun build_IncludesStateAndStoredFiles() {
        val stored = BackupStorageFile(
            file = BackupFileState("docs/a.txt", 0, 4, "aa"),
            storageRelativeFileName = "2026-12-25-T-12-00-00/file.aes256v1",
            storageFileNameSize = 80,
            storageIntegrityMethodInfo = "abcd",
        )
        val state = BackupState(
            versions = mutableListOf(
                BackupVersion(
                    1,
                    mutableListOf(
                        BackupSourceChanges(
                            BackupSourceItem("id", "C:\\docs", true),
                            mutableListOf(),
                            mutableListOf(),
                            mutableListOf(stored),
                        ),
                    ),
                ),
            ),
        )
        val stateFile = BackupStorageFile(
            file = BackupFileState(BackupNames.STATE_FILE, 0, 10, ""),
            storageRelativeFileName = BackupNames.STATE_FILE,
            storageFileNameSize = 120,
            storageIntegrityMethodInfo = "ffff",
        )

        val powershell = IntegrityVerificationScript.buildPowershell(state, stateFile)
        val shell = IntegrityVerificationScript.buildShell(state, stateFile)

        assertTrue(powershell.startsWith("<#"))
        assertTrue(powershell.contains("[FileInfo]::new(\"2026-12-25-T-12-00-00/file.aes256v1\", 80, \"abcd\")"))
        assertTrue(powershell.contains("[FileInfo]::new(\"${BackupNames.STATE_FILE}\", 120, \"ffff\")"))
        assertTrue(powershell.contains("\$fileInfos"))
        assertTrue(powershell.contains("ExecutionPolicy Bypass"))
        assertTrue(shell.startsWith("#!/usr/bin/env bash"))
        assertTrue(shell.contains("check_file '2026-12-25-T-12-00-00/file.aes256v1' 80 'abcd'"))
        assertTrue(shell.contains("check_file '${BackupNames.STATE_FILE}' 120 'ffff'"))
        assertTrue(shell.contains("sha512sum"))
    }
}
