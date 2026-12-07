package com.siarheikuchuk.butil.ui.controls

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.siarheikuchuk.butil.R

@Composable
fun HelpPage(modifier: Modifier = Modifier) {
    Column(
        modifier
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp, vertical = 16.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        Text(stringResource(R.string.menu_help), style = MaterialTheme.typography.headlineSmall)
        HelpBlock(R.string.incremental_backup_task_create, R.string.incremental_help)
        HelpBlock(R.string.synchronization_task_create, R.string.sync_help)
        HelpBlock(R.string.import_media_task_create, R.string.import_help)
        HelpBlock(R.string.ftps_server_task_create, R.string.ftps_help)
        HelpBlock(R.string.help_schedule, R.string.when_optional_hint, R.string.exact_alarm_needed)
        HelpBlock(R.string.left_menu_encryption, R.string.help_privacy)
        Text(stringResource(R.string.help_more), style = MaterialTheme.typography.bodyMedium)
        HelpProjectButton()
    }
}

@Composable
private fun HelpBlock(titleRes: Int, vararg bodyRes: Int) {
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Text(stringResource(titleRes), style = MaterialTheme.typography.titleMedium)
        bodyRes.forEach { res ->
            Text(stringResource(res), style = MaterialTheme.typography.bodyMedium)
        }
    }
}
