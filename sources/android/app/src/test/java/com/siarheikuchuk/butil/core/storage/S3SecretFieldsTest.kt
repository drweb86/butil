package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertEquals
import org.junit.Test

class S3SecretFieldsTest {
    @Test
    fun s3Settings_ProtectsAccessKeyAndSecretKey() {
        val settings = S3Settings(accessKey = "s3-access-key", secretKey = "s3-secret-key")

        assertEquals(
            mapOf("AccessKey" to "s3-access-key", "SecretKey" to "s3-secret-key"),
            settings.secretFields(),
        )

        val updated = settings.withSecrets(
            mapOf("AccessKey" to "enc::access", "SecretKey" to "enc::secret"),
        )
        assertEquals("enc::access", updated.accessKey)
        assertEquals("enc::secret", updated.secretKey)
    }
}
