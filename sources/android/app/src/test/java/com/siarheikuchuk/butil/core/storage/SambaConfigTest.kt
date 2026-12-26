package com.siarheikuchuk.butil.core.storage

import com.hierynomus.mssmb2.SMB2Dialect
import org.junit.Assert.assertTrue
import org.junit.Test

class SambaConfigTest {
    @Test
    fun smbConfig_RequiresSigningAndPrefersEncryption() {
        val config = SambaStorage.smbConfig()
        assertTrue(config.isSigningEnabled)
        assertTrue(config.isSigningRequired)
        assertTrue(config.isEncryptData)
        assertTrue(config.supportedDialects.any { it.isSmb3x })
        assertTrue(config.supportedDialects.contains(SMB2Dialect.SMB_3_1_1))
    }
}
