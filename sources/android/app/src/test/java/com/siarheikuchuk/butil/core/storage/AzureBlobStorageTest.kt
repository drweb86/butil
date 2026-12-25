package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertThrows
import org.junit.Test

class AzureBlobStorageTest {
    @Test
    fun constructor_RejectsInvalidContainerName() {
        assertThrows(IllegalArgumentException::class.java) {
            AzureBlobStorage(AzureBlobSettings(accountName = "mystorageacct", accountKey = "key", containerName = "Bad_Name"))
        }
        assertThrows(IllegalArgumentException::class.java) {
            AzureBlobStorage(AzureBlobSettings(accountName = "mystorageacct", accountKey = "key", containerName = "back/ups"))
        }
        assertThrows(IllegalArgumentException::class.java) {
            AzureBlobStorage(AzureBlobSettings(accountName = "mystorageacct", accountKey = "key", containerName = "back--ups"))
        }
    }

    @Test
    fun constructor_AcceptsValidContainerName() {
        AzureBlobStorage(AzureBlobSettings(accountName = "mystorageacct", accountKey = "key", containerName = "butil-backups"))
    }
}
