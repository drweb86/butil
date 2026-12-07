package com.siarheikuchuk.butil.ui.controls

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.NavigationDrawerItem
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import com.siarheikuchuk.butil.R

@Composable
fun HelpProjectButton() {
    val context = LocalContext.current
    OutlinedButton(onClick = { context.openProjectPage() }, modifier = Modifier.fillMaxWidth()) {
        Text(stringResource(R.string.help_project))
    }
}

@Composable
fun AboutProjectItem() {
    val context = LocalContext.current
    NavigationDrawerItem(
        label = { Text(stringResource(R.string.help_project)) },
        selected = false,
        onClick = { context.openProjectPage() },
    )
}

private fun Context.openProjectPage() {
    try {
        startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://github.com/drweb86/butil")))
    } catch (_: ActivityNotFoundException) {
    }
}
