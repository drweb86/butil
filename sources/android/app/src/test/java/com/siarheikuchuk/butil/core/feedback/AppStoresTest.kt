package com.siarheikuchuk.butil.core.feedback

import com.siarheikuchuk.butil.BuildConfig
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test

class AppStoresTest {
    @Test
    fun thisBuildEmbedsOnlyItsOwnStore() {
        val fields = listOf(
            BuildConfig.STORE_LISTING_URL,
            BuildConfig.STORE_RATING_URI,
            BuildConfig.STORE_PACKAGE,
            BuildConfig.STORE_RATING_ACTION,
            BuildConfig.STORE_RATING_EXTRA,
        ).joinToString("\n")
        val hosts = listOf("f-droid.org", "play.google.com", "rustore.ru", "appgallery.huawei.com")
        val own = hosts.filter { BuildConfig.STORE_LISTING_URL.contains(it) }
        assertEquals(listOf(own.single()), own)
        for (other in hosts - own.single()) {
            assertFalse(fields.contains(other))
        }
        if (!BuildConfig.STORE_RATING) {
            assertEquals("f-droid.org", own.single())
            assertFalse(fields.contains("market://"))
            assertFalse(fields.contains("com.android.vending"))
            assertFalse(fields.contains("ru.vk.store"))
            assertFalse(fields.contains("com.huawei.appmarket"))
        }
    }

    @Test
    fun ratingFollowsTheFlavorFlag() {
        assertEquals(BuildConfig.STORE_RATING, canRateThisBuild())
    }
}
