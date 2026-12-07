package com.siarheikuchuk.butil.core.feedback

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.net.Uri
import com.siarheikuchuk.butil.BuildConfig
import com.siarheikuchuk.butil.R

internal object StoreLinks {
    const val APPLICATION_ID = "com.siarheikuchuk.butil"
}

/**
 * True when this build may open its own store's rating page.
 * The listing URL and rating intents are compile-time fields, so other stores'
 * addresses are not present in this APK.
 */
internal fun canRateThisBuild(): Boolean = BuildConfig.STORE_RATING

internal object ReviewPrompt {
    private const val PREFS = "store_feedback"
    private const val ASKED = "asked"

    fun shouldAsk(context: Context): Boolean {
        if (BuildConfig.SCREENSHOTS) return false
        if (!canRateThisBuild()) return false
        return !context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getBoolean(ASKED, false)
    }

    fun markAsked(context: Context) {
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putBoolean(ASKED, true).apply()
    }
}

internal fun Context.openRating() {
    if (!canRateThisBuild()) return
    val intents = mutableListOf<Intent>()
    val action = BuildConfig.STORE_RATING_ACTION
    if (action.isNotEmpty()) {
        intents += Intent(action).apply {
            if (BuildConfig.STORE_PACKAGE.isNotEmpty()) setPackage(BuildConfig.STORE_PACKAGE)
            if (BuildConfig.STORE_RATING_EXTRA.isNotEmpty()) {
                putExtra(BuildConfig.STORE_RATING_EXTRA, StoreLinks.APPLICATION_ID)
            }
        }
    }
    val uri = BuildConfig.STORE_RATING_URI
    if (uri.isNotEmpty()) {
        val deepLink = view(uri)
        if (BuildConfig.STORE_PACKAGE.isNotEmpty()) deepLink.setPackage(BuildConfig.STORE_PACKAGE)
        intents += deepLink
    }
    if (BuildConfig.STORE_LISTING_URL.isNotEmpty()) intents += view(BuildConfig.STORE_LISTING_URL)
    startFirst(intents)
}

internal fun Context.shareApp() {
    val text = getString(R.string.share_message, BuildConfig.STORE_LISTING_URL)
    val send = Intent(Intent.ACTION_SEND).apply {
        type = "text/plain"
        putExtra(Intent.EXTRA_TEXT, text)
    }
    startFirst(listOf(Intent.createChooser(send, getString(R.string.menu_share))))
}

private fun view(url: String): Intent = Intent(Intent.ACTION_VIEW, Uri.parse(url))

private fun Context.startFirst(intents: List<Intent>) {
    for (intent in intents) {
        try {
            startActivity(intent)
            return
        } catch (_: ActivityNotFoundException) {
        }
    }
}
