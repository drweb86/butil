package com.siarheikuchuk.butil.ui.controls

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ExposedDropdownMenu
import androidx.compose.material3.ExposedDropdownMenuBox
import androidx.compose.material3.ExposedDropdownMenuDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ExposedDropdownMenuAnchorType
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TimePicker
import androidx.compose.material3.rememberTimePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import com.siarheikuchuk.butil.R
import com.siarheikuchuk.butil.core.storage.AzureBlobSettings
import com.siarheikuchuk.butil.core.storage.FolderSettings
import com.siarheikuchuk.butil.core.storage.FtpsSettings
import com.siarheikuchuk.butil.core.storage.RemotePaths
import com.siarheikuchuk.butil.core.storage.S3Settings
import com.siarheikuchuk.butil.core.storage.SftpSettings
import com.siarheikuchuk.butil.core.storage.StorageCatalog
import com.siarheikuchuk.butil.core.storage.StorageFactory
import com.siarheikuchuk.butil.core.storage.StorageFieldKind
import com.siarheikuchuk.butil.core.storage.StorageFieldSpec
import com.siarheikuchuk.butil.core.storage.StorageSettings
import com.siarheikuchuk.butil.core.storage.WebDavSettings
import com.siarheikuchuk.butil.core.tasks.AppTask
import com.siarheikuchuk.butil.core.tasks.BackupClock
import com.siarheikuchuk.butil.core.tasks.FtpsServerTask
import com.siarheikuchuk.butil.core.tasks.ImportMediaRules
import com.siarheikuchuk.butil.core.tasks.ImportMediaTask
import com.siarheikuchuk.butil.core.services.PasswordGenerator
import com.siarheikuchuk.butil.core.tasks.IncrementalBackupRunner
import com.siarheikuchuk.butil.core.tasks.IncrementalBackupTask
import com.siarheikuchuk.butil.core.tasks.StoragePasswordRotation
import com.siarheikuchuk.butil.core.tasks.Schedule
import com.siarheikuchuk.butil.core.tasks.SourceFolder
import com.siarheikuchuk.butil.core.tasks.SynchronizationTask
import com.siarheikuchuk.butil.core.tasks.UploadFolderStore
import com.siarheikuchuk.butil.core.tasks.UploadScheduler
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate
import java.time.ZoneOffset

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun TaskEditor(
    kind: String,
    existingName: String?,
    onClose: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val context = LocalContext.current
    val store = remember { UploadFolderStore(context) }
    val form = remember(kind, existingName) { TaskDraft(store, kind, existingName) }
    val scope = rememberCoroutineScope()
    var message by remember { mutableStateOf<String?>(null) }
    var busy by remember { mutableStateOf(false) }
    var confirmPasswordChange by remember { mutableStateOf(false) }
    var showTime by remember { mutableStateOf(false) }
    val timeState = rememberTimePickerState(form.hour, form.minute, true)
    val pickFolder = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri != null) {
            keepTree(context, uri)
            form.pendingFolder?.let { target -> target.value = uri.toString() }
        }
    }
    val title = stringResource(titleRes(kind))
    Column(
        modifier.padding(horizontal = 20.dp, vertical = 12.dp).verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Text(title, style = MaterialTheme.typography.headlineSmall)
        val browse: (DraftValue) -> Unit = {
            form.pendingFolder = it
            pickFolder.launch(null)
        }
        TaskSection("✅", stringResource(R.string.field_name)) {
            OutlinedTextField(form.name, { form.name = it }, modifier = Modifier.fillMaxWidth(), singleLine = true, isError = form.nameError != null, supportingText = form.nameError?.let { { Text(it) } })
            Text(stringResource(helpRes(kind)), style = MaterialTheme.typography.bodyMedium)
        }
        when (kind) {
            "Incremental" -> {
                TaskSection("💾", stringResource(R.string.left_menu_what)) { IncrementalFields(form, busy, browse) }
                TaskSection("💾", stringResource(R.string.left_menu_where)) { StorageBlock(stringResource(R.string.incremental_storage_help), form.where, busy, browse) }
                TaskSection("🔒", stringResource(R.string.left_menu_encryption)) { PasswordLine(form, busy) }
            }
            "ImportMedia" -> {
                TaskSection("💾", stringResource(R.string.import_source_title)) { StorageBlock(stringResource(R.string.import_source_help), form.source, busy, browse) }
                TaskSection("📷", stringResource(R.string.left_menu_what)) { ImportWhatFields(form) }
                TaskSection("🖼", stringResource(R.string.left_menu_where)) { ImportWhereFields(form, busy, browse) }
            }
            "Synchronization" -> {
                TaskSection("📁", stringResource(R.string.left_menu_what)) { SyncFields(form, busy, browse) }
                TaskSection("💾", stringResource(R.string.left_menu_where)) { StorageBlock(stringResource(R.string.sync_storage_help), form.where, busy, browse) }
                TaskSection("🔒", stringResource(R.string.left_menu_encryption)) { PasswordLine(form, busy) }
            }
            "BUtilServer" -> TaskSection("🖥️",stringResource(R.string.ftps_server_title)) { ServerFields(form, busy, browse) }
        }
        TaskSection("⏰", stringResource(R.string.left_menu_when)) {
            Text(stringResource(R.string.when_optional_hint), style = MaterialTheme.typography.bodySmall)
            Text(stringResource(R.string.days_choose))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                scheduleDays.forEach { (day, label) ->
                    FilterChip(selected = day in form.days, onClick = { if (day in form.days) form.days.remove(day) else form.days.add(day) }, label = { Text(stringResource(label)) })
                }
            }
            OutlinedButton(onClick = { showTime = true }, enabled = !busy) { Text("%02d:%02d".format(form.hour, form.minute)) }
            if (showTime) {
                TimePicker(state = timeState)
                Button(onClick = { form.hour = timeState.hour; form.minute = timeState.minute; showTime = false }) { Text(stringResource(R.string.button_ok)) }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Checkbox(form.runAtLogin, { form.runAtLogin = it })
                Text(stringResource(R.string.run_at_login))
            }
            ExactAlarmNotice(form.days.isNotEmpty() || form.runAtLogin)
        }
        if (busy) LinearProgressIndicator(Modifier.fillMaxWidth())
        if (!message.isNullOrBlank()) {
            Text(
                message!!,
                color = MaterialTheme.colorScheme.error,
                fontFamily = if (message!!.contains("SHA-256:")) FontFamily.Monospace else null,
            )
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(enabled = !busy, onClick = {
                val error = form.validate(store)
                if (error != null) {
                    message = error
                    return@Button
                }
                busy = true
                scope.launch {
                    val tested = withContext(Dispatchers.IO) { form.test(context) }
                    if (tested.trust != null && tested.storage != null) {
                        form.storageDraft().applyDetected(tested.storage)
                        message = tested.trust
                        busy = false
                        return@launch
                    }
                    message = tested.error
                    if (tested.error == null) {
                        if (form.passwordChanged()) {
                            val needsConfirm = withContext(Dispatchers.IO) { form.passwordChangeNeedsConfirmation(context) }
                            if (needsConfirm) {
                                confirmPasswordChange = true
                                busy = false
                                return@launch
                            }
                        }
                        form.save(store)
                        UploadScheduler.reschedule(context, form.task())
                        onClose()
                    }
                    busy = false
                }
            }) { Text(stringResource(R.string.button_ok)) }
            OutlinedButton(onClick = onClose, enabled = !busy) { Text(stringResource(R.string.button_cancel)) }
        }
    }
    if (confirmPasswordChange) {
        AlertDialog(
            onDismissRequest = { if (!busy) confirmPasswordChange = false },
            text = { Text(stringResource(R.string.password_change_confirm)) },
            confirmButton = {
                TextButton(
                    enabled = !busy,
                    onClick = {
                        confirmPasswordChange = false
                        busy = true
                        scope.launch {
                            val rotationError = withContext(Dispatchers.IO) { form.rotatePassword(context) }
                            if (rotationError != null) {
                                message = rotationError
                                busy = false
                                return@launch
                            }
                            form.save(store)
                            UploadScheduler.reschedule(context, form.task())
                            busy = false
                            onClose()
                        }
                    },
                ) { Text(stringResource(R.string.button_ok)) }
            },
            dismissButton = {
                TextButton(enabled = !busy, onClick = { confirmPasswordChange = false }) {
                    Text(stringResource(R.string.button_cancel))
                }
            },
        )
    }
}

@Composable
private fun IncrementalFields(form: TaskDraft, busy: Boolean, browse: (DraftValue) -> Unit) {
    Text(stringResource(R.string.source_folders))
    form.folders.forEach { folder ->
        BrowseLine(
            label = null,
            value = folderLabel(folder.value),
            placeholder = stringResource(R.string.folder_empty),
            action = stringResource(R.string.field_folder_browse),
            enabled = !busy,
            trailing = {
                IconButton(onClick = { form.folders.remove(folder) }, enabled = !busy) {
                    Icon(Icons.Filled.Close, contentDescription = stringResource(R.string.remove_folder))
                }
            },
        ) { browse(folder) }
    }
    OutlinedButton(onClick = { form.folders += DraftValue("") }, enabled = !busy) { Text(stringResource(R.string.add_folder)) }
    OutlinedTextField(form.exclude, { form.exclude = it }, modifier = Modifier.fillMaxWidth(), label = { Text(stringResource(R.string.field_exclude)) }, supportingText = { Text(stringResource(R.string.exclude_help)) }, minLines = 3)
}

@Composable
private fun PasswordLine(form: TaskDraft, busy: Boolean) {
    val context = LocalContext.current
    SecretLine(stringResource(R.string.field_password), form.password, { form.password = it }, !busy)
    Text(stringResource(R.string.password_help), style = MaterialTheme.typography.bodySmall)
    OutlinedButton(
        onClick = { form.password = PasswordGenerator.generate() },
        enabled = !busy,
    ) { Text(stringResource(R.string.password_generate)) }
    OutlinedButton(
        onClick = {
            val clipboard = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
            clipboard.setPrimaryClip(ClipData.newPlainText("password", form.password))
        },
        enabled = !busy && form.password.isNotEmpty(),
    ) { Text(stringResource(R.string.button_copy)) }
    Text(stringResource(R.string.password_save_copy_help), style = MaterialTheme.typography.bodySmall)
}

@Composable
private fun ImportWhatFields(form: TaskDraft) {
    OutlinedTextField(form.extensions, { form.extensions = it }, modifier = Modifier.fillMaxWidth(), label = { Text(stringResource(R.string.import_extensions)) }, supportingText = { Text(stringResource(R.string.import_extensions_help)) })
    Column {
        CheckLine(stringResource(R.string.import_skip), form.skipImported) { form.skipImported = it }
        Text(stringResource(R.string.import_skip_help), style = MaterialTheme.typography.bodySmall)
    }
    CheckLine(stringResource(R.string.import_delete), form.deleteSource) { form.deleteSource = it }
    OutlinedTextField(form.minimumDate, { form.minimumDate = it }, modifier = Modifier.fillMaxWidth(), label = { Text(stringResource(R.string.import_min_date)) }, singleLine = true)
}

@Composable
private fun ImportWhereFields(form: TaskDraft, busy: Boolean, browse: (DraftValue) -> Unit) {
    FolderLine(stringResource(R.string.import_output_folder), form.output, busy) { browse(form.output) }
    ChoiceLine(stringResource(R.string.import_transform), form.transform, ImportMediaRules.presets.map { it to it }, !busy) { form.transform = it }
    OutlinedTextField(form.transform, { form.transform = it }, modifier = Modifier.fillMaxWidth(), supportingText = { Text(stringResource(R.string.import_transform_help)) })
    val example = ImportMediaRules.example(LocalContext.current, form.transform, form.output.value.ifBlank { "Pictures" })
    if (example != null) Text(example, style = MaterialTheme.typography.bodySmall)
}

@Composable
private fun SyncFields(form: TaskDraft, busy: Boolean, browse: (DraftValue) -> Unit) {
    FolderLine(stringResource(R.string.field_folder), form.output, busy) { browse(form.output) }
    ChoiceLine(
        stringResource(R.string.sync_mode),
        form.mode,
        listOf(
            "Read" to stringResource(R.string.sync_mode_read),
            "Two-way" to stringResource(R.string.sync_mode_two_way),
            "Write" to stringResource(R.string.sync_mode_write),
        ),
        !busy,
        when (form.mode) {
            "Two-way" -> stringResource(R.string.sync_mode_two_way_help)
            "Write" -> stringResource(R.string.sync_mode_write_help)
            else -> stringResource(R.string.sync_mode_read_help)
        },
    ) { form.mode = it }
    if (form.repository.isNotBlank()) {
        OutlinedTextField(form.repository, { form.repository = it }, modifier = Modifier.fillMaxWidth(), label = { Text(stringResource(R.string.sync_repository)) })
    }
}

@Composable
private fun ServerFields(form: TaskDraft, busy: Boolean, browse: (DraftValue) -> Unit) {
    FolderLine(stringResource(R.string.field_folder), form.output, busy) { browse(form.output) }
    NumberLine(stringResource(R.string.ftps_port), form.port, { form.port = it }, !busy)
    OutlinedTextField(form.user, { form.user = it }, modifier = Modifier.fillMaxWidth(), label = { Text(stringResource(R.string.ftps_user)) }, singleLine = true)
    SecretLine(stringResource(R.string.field_password), form.password, { form.password = it }, !busy)
    ChoiceLine(
        stringResource(R.string.ftps_access),
        form.access,
        listOf(
            "Read and write" to stringResource(R.string.ftps_read_write),
            "Read only" to stringResource(R.string.ftps_read_only),
        ),
        !busy,
    ) { form.access = it }
    NumberLine(stringResource(R.string.ftps_duration), form.duration, { form.duration = it }, !busy, stringResource(R.string.ftps_duration_help))
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun StorageBlock(help: String, draft: StorageDraft, busy: Boolean, browse: (DraftValue) -> Unit) {
    Text(help, style = MaterialTheme.typography.bodyMedium)
    var open by remember { mutableStateOf(false) }
    val current = StorageCatalog.providers.first { it.jsonType == draft.provider }
    ExposedDropdownMenuBox(expanded = open, onExpandedChange = { open = it }) {
        OutlinedTextField(textOf(current.displayNameRes, current.displayName), {}, readOnly = true, label = { Text(stringResource(R.string.field_protocol)) }, trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(open) }, modifier = Modifier.menuAnchor(ExposedDropdownMenuAnchorType.PrimaryNotEditable).fillMaxWidth())
        ExposedDropdownMenu(expanded = open, onDismissRequest = { open = false }) {
            StorageCatalog.providers.forEach { provider ->
                DropdownMenuItem(text = { Text(textOf(provider.displayNameRes, provider.displayName)) }, onClick = { draft.choose(provider.jsonType); open = false })
            }
        }
    }
    draft.fields.filter { !it.hidden }.forEach { field ->
        val fieldLabel = textOf(field.labelRes, field.label)
        when (field.spec.kind) {
            StorageFieldKind.PASSWORD -> SecretLine(fieldLabel, field.value, { field.value = it }, !busy)
            StorageFieldKind.INTEGER -> NumberLine(fieldLabel, field.value, { field.value = it; draft.applyRules() }, !busy)
            StorageFieldKind.ENUM -> {
                ChoiceLine(fieldLabel, field.value, field.spec.choices.map { it.value to textOf(it.labelRes, it.label) }, !busy) { selected ->
                    field.value = selected
                    draft.applyRules()
                }
            }
            StorageFieldKind.FOLDER, StorageFieldKind.FILE -> FolderLine(fieldLabel, field, busy, field.spec.placeholder) { browse(field) }
            StorageFieldKind.TEXT -> OutlinedTextField(field.value, { field.value = it }, modifier = Modifier.fillMaxWidth(), label = { Text(fieldLabel) }, singleLine = true, enabled = !busy)
        }
    }
    NumberLine(stringResource(R.string.upload_quota), draft.quota, { draft.quota = it }, !busy, stringResource(R.string.upload_quota_help))
}

@Composable
private fun textOf(res: Int, fallback: String) = if (res != 0) stringResource(res) else fallback

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun ChoiceLine(label: String, current: String, options: List<Pair<String, String>>, enabled: Boolean, help: String? = null, onSelect: (String) -> Unit = {}) {
    var open by remember { mutableStateOf(false) }
    val selected = options.firstOrNull { it.first == current }?.second ?: current
    ExposedDropdownMenuBox(expanded = open, onExpandedChange = { if (enabled) open = it }) {
        OutlinedTextField(selected, {}, readOnly = true, label = { Text(label) }, supportingText = help?.let { { Text(it) } }, trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(open) }, modifier = Modifier.menuAnchor(ExposedDropdownMenuAnchorType.PrimaryNotEditable).fillMaxWidth())
        ExposedDropdownMenu(expanded = open, onDismissRequest = { open = false }) {
            options.forEach { (value, text) ->
                DropdownMenuItem(text = { Text(text) }, onClick = {
                    onSelect(value)
                    open = false
                })
            }
        }
    }
}

@Composable
private fun FolderLine(label: String, value: DraftValue, busy: Boolean, placeholder: String = stringResource(R.string.folder_empty), browse: () -> Unit) {
    BrowseLine(label, folderLabel(value.value), placeholder, stringResource(R.string.field_folder_browse), !busy, onBrowse = browse)
}

@Composable
private fun SecretLine(label: String, value: String, onChange: (String) -> Unit, enabled: Boolean) {
    OutlinedTextField(value, onChange, modifier = Modifier.fillMaxWidth(), label = { Text(label) }, visualTransformation = PasswordVisualTransformation(), singleLine = true, enabled = enabled)
}

@Composable
private fun NumberLine(label: String, value: String, onChange: (String) -> Unit, enabled: Boolean, help: String? = null) {
    OutlinedTextField(value, onChange, modifier = Modifier.fillMaxWidth(), label = { Text(label) }, supportingText = help?.let { { Text(it) } }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number), singleLine = true, enabled = enabled)
}

@Composable
private fun CheckLine(label: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Checkbox(checked, onChange)
        Text(label)
    }
}

internal fun titleRes(kind: String) = when (kind) {
    "Incremental" -> R.string.incremental_backup_task_create
    "ImportMedia" -> R.string.import_media_task_create
    "Synchronization" -> R.string.synchronization_task_create
    else -> R.string.ftps_server_task_create
}

private fun helpRes(kind: String) = when (kind) {
    "Incremental" -> R.string.incremental_help
    "ImportMedia" -> R.string.import_help
    "Synchronization" -> R.string.sync_help
    else -> R.string.ftps_help
}

private val scheduleDays = listOf(
    1 to R.string.days_monday,
    2 to R.string.days_tuesday,
    3 to R.string.days_wednesday,
    4 to R.string.days_thursday,
    5 to R.string.days_friday,
    6 to R.string.days_saturday,
    0 to R.string.days_sunday,
)

private fun keepTree(context: android.content.Context, uri: Uri) {
    val flags = android.content.Intent.FLAG_GRANT_READ_URI_PERMISSION or android.content.Intent.FLAG_GRANT_WRITE_URI_PERMISSION
    try {
        context.contentResolver.takePersistableUriPermission(uri, flags)
    } catch (_: SecurityException) {
    }
}

private fun folderLabel(value: String): String {
    if (value.isBlank()) return ""
    if (!value.startsWith("content:")) return value
    return Uri.parse(value).lastPathSegment ?: value
}

open class DraftValue(initial: String) {
    open var value by mutableStateOf(initial)
}

private class DraftField(val spec: StorageFieldSpec, initial: String) : DraftValue(initial) {
    var hidden by mutableStateOf(false)
    var label by mutableStateOf(spec.label)
    var labelRes by mutableStateOf(spec.labelRes)
}

private class StorageDraft(initial: StorageSettings) {
    var provider by mutableStateOf(initial.jsonType)
    var quota by mutableStateOf(initial.quotaGb.toString())
    val fields = mutableStateListOf<DraftField>()
    private var preserved: StorageSettings = initial

    init { fill(initial) }

    fun choose(type: String) {
        if (type == provider) return
        preserved = settings()
        provider = type
        fields.clear()
        StorageCatalog.find(type).fields.forEach { fields += DraftField(it, it.defaultValue) }
        applyRules()
    }

    fun applyRules() {
        repeat(24) {
            var wrote = false
            fields.forEach { field ->
                field.hidden = false
                field.label = field.spec.label
                field.labelRes = field.spec.labelRes
            }
            for (field in fields) {
                val rule = field.spec.rules.firstOrNull { it.whenValue == field.value } ?: continue
                for (patch in rule.patches) {
                    val target = fields.firstOrNull { it.spec.key == patch.target } ?: continue
                    if (patch.label != null) {
                        target.label = patch.label
                        target.labelRes = patch.labelRes
                    }
                    target.hidden = patch.hidden
                    if (patch.value != null && target.value != patch.value) {
                        target.value = patch.value
                        wrote = true
                    }
                }
            }
            if (!wrote) return
        }
    }

    fun settings(): StorageSettings {
        val values = fields.associate { it.spec.key to it.value }
        return StorageCatalog.toSettings(provider, values, quota.toLongOrNull() ?: 0, preserved)
    }

    fun applyDetected(settings: StorageSettings) {
        preserved = settings
        quota = settings.quotaGb.toString()
        fill(settings)
    }

    private fun fill(settings: StorageSettings) {
        provider = settings.jsonType
        val values = StorageCatalog.fieldValues(settings)
        fields.clear()
        StorageCatalog.find(settings.jsonType).fields.forEach { spec ->
            fields += DraftField(spec, values[spec.key] ?: spec.defaultValue)
        }
        applyRules()
    }
}

private class TaskDraft(store: UploadFolderStore, private val kind: String, existingName: String?) {
    private val original = existingName
    private val loaded = existingName?.let { store.loadAny(it) }
    private val originalPassword = passwordOf(loaded)
    var name by mutableStateOf(loaded?.name ?: "")
    var nameError by mutableStateOf<String?>(null)
    var password by mutableStateOf(passwordOf(loaded))
    val folders = mutableStateListOf<DraftValue>().apply {
        if (loaded is IncrementalBackupTask) addAll(loaded.items.map { DraftValue(it.target) })
    }
    var exclude by mutableStateOf((loaded as? IncrementalBackupTask)?.fileExcludePatterns?.joinToString("\n").orEmpty())
    var output = DraftValue(outputOf(loaded))
    var transform by mutableStateOf((loaded as? ImportMediaTask)?.transformFileName ?: ImportMediaRules.presets.first())
    var extensions by mutableStateOf(
        when (val task = loaded) {
            is ImportMediaTask -> task.fileExtensions?.joinToString(", ").orEmpty()
            else -> if (kind == "ImportMedia") ImportMediaRules.defaultExtensions.joinToString(", ") else ""
        },
    )
    var skipImported by mutableStateOf((loaded as? ImportMediaTask)?.skipAlreadyImportedFiles ?: true)
    var deleteSource by mutableStateOf((loaded as? ImportMediaTask)?.deleteCopiedDataOnSourceMedia ?: false)
    var minimumDate by mutableStateOf((loaded as? ImportMediaTask)?.fileLastWriteTimeMinMillis?.let { millis ->
        java.time.Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate().toString()
    }.orEmpty())
    var mode by mutableStateOf(
        when ((loaded as? SynchronizationTask)?.synchronizationMode) {
            SynchronizationTask.MODE_TWO_WAY -> "Two-way"
            SynchronizationTask.MODE_WRITE -> "Write"
            else -> "Read"
        },
    )
    var repository by mutableStateOf((loaded as? SynchronizationTask)?.repositorySubfolder.orEmpty())
    var port by mutableStateOf(((loaded as? FtpsServerTask)?.port ?: 10999).toString())
    var user by mutableStateOf((loaded as? FtpsServerTask)?.username ?: "user")
    var access by mutableStateOf(if ((loaded as? FtpsServerTask)?.folderAccess == FtpsServerTask.ACCESS_READ_ONLY) "Read only" else "Read and write")
    var duration by mutableStateOf(((loaded as? FtpsServerTask)?.durationMinutes ?: 30).toString())
    var hour by mutableStateOf(loaded?.schedule?.hour ?: 23)
    var minute by mutableStateOf(loaded?.schedule?.minute ?: 50)
    var runAtLogin by mutableStateOf(loaded?.schedule?.runAtLogin ?: false)
    val days = mutableStateListOf<Int>().apply { addAll(loaded?.schedule?.days ?: emptySet()) }
    val where = StorageDraft(whereOf(loaded, kind))
    val source = StorageDraft((loaded as? ImportMediaTask)?.from ?: FolderSettings())
    var pendingFolder: DraftValue? = null

    fun validate(store: UploadFolderStore): String? {
        nameError = store.validateName(name, original)
        if (nameError != null) return nameError
        pathPrefixError(store, where.settings())?.let { return it }
        if (kind == "ImportMedia") pathPrefixError(store, source.settings())?.let { return it }
        return when (kind) {
            "Incremental" -> when {
                folders.none { it.value.isNotBlank() } -> "Add at least one folder."
                password.isBlank() -> store.text(R.string.error_password_not_specified)
                else -> null
            }
            "ImportMedia" -> when {
                output.value.isBlank() -> "Output folder is not specified."
                else -> ImportMediaRules.validateTransform(store.appContext, transform)
            }
            "Synchronization" -> when {
                output.value.isBlank() -> store.text(R.string.error_folder_not_specified)
                password.isBlank() -> store.text(R.string.error_password_not_specified)
                repository.isNotBlank() -> "Repository subfolder is no longer supported. Clear it and save the task."
                else -> null
            }
            else -> when {
                output.value.isBlank() -> store.text(R.string.error_folder_not_specified)
                user.isBlank() -> store.text(R.string.error_user_not_specified)
                password.isBlank() -> store.text(R.string.error_password_not_specified)
                port.toIntOrNull() !in 1..65535 -> store.text(R.string.error_port_invalid)
                (duration.toLongOrNull() ?: 0) !in 1..FtpsServerTask.MAX_DURATION_MINUTES -> "Duration is invalid."
                else -> null
            }
        }
    }

    private fun pathPrefixError(store: UploadFolderStore, settings: StorageSettings): String? {
        val prefix = when (settings) {
            is S3Settings -> settings.pathPrefix
            is AzureBlobSettings -> settings.pathPrefix
            else -> return null
        }
        if (prefix.isNotBlank() && !RemotePaths.isValidRelative(prefix)) {
            return store.text(R.string.error_path_prefix_invalid)
        }
        return null
    }

    fun storageDraft(): StorageDraft = if (kind == "ImportMedia") source else where

    fun test(context: android.content.Context): TaskTestResult {
        val settings = if (kind == "BUtilServer") null else storageDraft().settings()
        if (settings != null) {
            val beforeCertificate = settings.trustedCertificateOrEmpty()
            val beforeFingerprint = (settings as? SftpSettings)?.fingerPrintSha256.orEmpty()
            val error = StorageFactory.test(context, settings)
            val trust = detectedTrustMessage(context, settings, beforeCertificate, beforeFingerprint)
            if (trust != null) return TaskTestResult(settings, trust, error)
            if (error != null) return TaskTestResult(settings, null, error)
        }
        val folder = if (kind == "Incremental") folders.firstOrNull { it.value.isNotBlank() }?.value else output.value
        if (!folder.isNullOrBlank()) {
            val folderError = StorageFactory.test(context, FolderSettings(destinationFolder = folder))
            if (folderError != null) return TaskTestResult(settings, null, folderError)
        }
        return TaskTestResult(settings, null, null)
    }

    fun passwordChanged(): Boolean {
        return original != null &&
            (kind == "Incremental" || kind == "Synchronization") &&
            password != originalPassword
    }

    fun passwordChangeNeedsConfirmation(context: android.content.Context): Boolean {
        if (!passwordChanged()) return false
        val work = java.io.File(context.cacheDir, "password-check-" + System.nanoTime()).apply { mkdirs() }
        return try {
            StorageFactory.open(context, storageDraft().settings(), autodetect = false).use { storage ->
                StoragePasswordRotation.stateExists(storage) &&
                    !StoragePasswordRotation.storageAlreadyUsesPassword(storage, password, work)
            }
        } catch (_: Exception) {
            false
        } finally {
            work.deleteRecursively()
        }
    }

    fun rotatePassword(context: android.content.Context): String? {
        if (!passwordChanged()) return null
        val work = java.io.File(context.cacheDir, "password-change-" + System.nanoTime()).apply { mkdirs() }
        return try {
            StorageFactory.open(context, storageDraft().settings(), autodetect = false).use { storage ->
                val error = StoragePasswordRotation.change(
                    storage,
                    originalPassword,
                    password,
                    work,
                    context.getString(R.string.integrity_verification_script_ps1),
                    context.getString(R.string.integrity_verification_script_sh),
                )
                if (error == null) null
                else context.getString(R.string.password_change_failed) + "\n" + error
            }
        } catch (error: Exception) {
            context.getString(R.string.password_change_failed) + "\n" + (error.message ?: error.toString())
        } finally {
            work.deleteRecursively()
        }
    }

    fun save(store: UploadFolderStore) {
        store.saveAny(task(), original)
    }

    fun task(): AppTask {
        val schedule = Schedule(days.toMutableSet(), hour, minute, runAtLogin)
        val trimmed = name.trimEnd()
        return when (kind) {
            "Incremental" -> IncrementalBackupTask(
                name = trimmed,
                items = folders.filter { it.value.isNotBlank() }.map { SourceFolder(target = it.value) }.toMutableList(),
                fileExcludePatterns = exclude.lines().map { it.trim() }.filter { it.isNotEmpty() }.toMutableList(),
                password = password,
                storage = where.settings(),
                schedule = schedule,
            )
            "ImportMedia" -> ImportMediaTask(
                name = trimmed,
                transformFileName = transform,
                from = source.settings(),
                destinationFolder = output.value,
                skipAlreadyImportedFiles = skipImported,
                deleteCopiedDataOnSourceMedia = deleteSource,
                fileExtensions = ImportMediaRules.parseExtensions(extensions).toMutableList().ifEmpty { null },
                fileLastWriteTimeMinMillis = minimumDate.takeIf { it.isNotBlank() }?.let { LocalDate.parse(it).atStartOfDay().toInstant(ZoneOffset.UTC).toEpochMilli() },
                schedule = schedule,
            )
            "Synchronization" -> SynchronizationTask(
                name = trimmed,
                localFolder = output.value,
                repositorySubfolder = repository.ifBlank { null },
                synchronizationMode = when (mode) {
                    "Two-way" -> SynchronizationTask.MODE_TWO_WAY
                    "Write" -> SynchronizationTask.MODE_WRITE
                    else -> SynchronizationTask.MODE_READ
                },
                password = password,
                storage = where.settings(),
                schedule = schedule,
            )
            else -> FtpsServerTask(
                name = trimmed,
                port = port.toIntOrNull() ?: 10999,
                username = user,
                password = password,
                folder = output.value,
                folderAccess = if (access == "Read only") FtpsServerTask.ACCESS_READ_ONLY else FtpsServerTask.ACCESS_READ_WRITE,
                durationMinutes = duration.toLongOrNull() ?: 30,
                schedule = schedule,
            )
        }
    }
}

private fun passwordOf(task: AppTask?): String = when (task) {
    is IncrementalBackupTask -> task.password
    is SynchronizationTask -> task.password
    is FtpsServerTask -> task.password
    else -> ""
}

private fun outputOf(task: AppTask?): String = when (task) {
    is ImportMediaTask -> task.destinationFolder
    is SynchronizationTask -> task.localFolder
    is FtpsServerTask -> task.folder
    else -> ""
}

private class TaskTestResult(
    val storage: StorageSettings?,
    val trust: String?,
    val error: String?,
)

private data class TrustProbe(val trust: String?, val error: String?)

private fun probeTrust(context: android.content.Context, settings: StorageSettings): TrustProbe {
    val beforeCertificate = settings.trustedCertificateOrEmpty()
    val beforeFingerprint = (settings as? SftpSettings)?.fingerPrintSha256.orEmpty()
    val error = try {
        StorageFactory.open(context, settings, autodetect = true).use { it.test() }
    } catch (error: Exception) {
        error.message ?: error.toString()
    }
    val trust = detectedTrustMessage(context, settings, beforeCertificate, beforeFingerprint)
    return TrustProbe(trust, if (trust != null) null else error)
}

private fun whereOf(task: AppTask?, kind: String): StorageSettings = when (task) {
    is IncrementalBackupTask -> task.storage
    is SynchronizationTask -> task.storage
    is ImportMediaTask -> FolderSettings(destinationFolder = task.destinationFolder)
    else -> FolderSettings()
}.let { if (kind == "ImportMedia") FolderSettings() else it }

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun RestorePage(onClose: () -> Unit, modifier: Modifier = Modifier, taskName: String? = null) {
    val context = LocalContext.current
    val seeded = remember(taskName) {
        if (taskName.isNullOrBlank()) null
        else runCatching { UploadFolderStore(context).loadAny(taskName) }.getOrNull()
    }
    val draft = remember(taskName) {
        StorageDraft(
            when (seeded) {
                is IncrementalBackupTask -> seeded.storage
                is SynchronizationTask -> seeded.storage
                else -> FolderSettings()
            },
        )
    }
    var password by remember(taskName) {
        mutableStateOf(
            when (seeded) {
                is IncrementalBackupTask -> seeded.password
                is SynchronizationTask -> seeded.password
                else -> ""
            },
        )
    }
    val destination = remember { DraftValue("") }
    var pending by remember { mutableStateOf<DraftValue?>(null) }
    var versions by remember { mutableStateOf<List<Long>>(emptyList()) }
    var selected by remember { mutableStateOf<Long?>(null) }
    var message by remember { mutableStateOf<String?>(null) }
    var busy by remember { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri != null) {
            keepTree(context, uri)
            pending?.value = uri.toString()
        }
    }
    Column(modifier.padding(20.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(stringResource(R.string.task_restore), style = MaterialTheme.typography.headlineSmall)
        Text(stringResource(R.string.restore_help))
        SecretLine(stringResource(R.string.field_password), password, { password = it }, !busy)
        StorageBlock(stringResource(R.string.incremental_storage_help), draft, busy) {
            pending = it
            pick.launch(null)
        }
        FolderLine(stringResource(R.string.restore_destination), destination, busy) {
            pending = destination
            pick.launch(null)
        }
        if (versions.isNotEmpty()) {
            Text(stringResource(R.string.restore_version))
            versions.forEach { version ->
                FilterChip(
                    selected = selected == version,
                    onClick = { selected = version },
                    label = { Text(BackupClock.versionFolder(version)) },
                )
            }
        }
        if (busy) LinearProgressIndicator(Modifier.fillMaxWidth())
        if (!message.isNullOrBlank()) {
            Text(
                message!!,
                color = MaterialTheme.colorScheme.error,
                fontFamily = if (message!!.contains("SHA-256:")) FontFamily.Monospace else null,
            )
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedButton(enabled = !busy, onClick = {
                busy = true
                message = null
                scope.launch {
                    val settings = draft.settings()
                    if (settings is FtpsSettings || settings is SftpSettings ||
                        settings is WebDavSettings || settings is S3Settings || settings is AzureBlobSettings
                    ) {
                        val probe = withContext(Dispatchers.IO) { probeTrust(context, settings) }
                        if (probe.trust != null) {
                            draft.applyDetected(settings)
                            message = probe.trust
                            versions = emptyList()
                            busy = false
                            return@launch
                        }
                        if (probe.error != null) {
                            message = probe.error
                            versions = emptyList()
                            busy = false
                            return@launch
                        }
                    }
                    val found = withContext(Dispatchers.IO) {
                        runCatching {
                            IncrementalBackupRunner(context).versions(
                                IncrementalBackupTask(password = password, storage = draft.settings()),
                            ).map { it.backupDateUtcMillis }
                        }
                    }
                    versions = found.getOrElse {
                        message = it.message
                        emptyList()
                    }
                    selected = versions.lastOrNull()
                    busy = false
                }
            }) { Text(stringResource(R.string.restore_load)) }
            Button(enabled = !busy && selected != null, onClick = {
                val version = selected ?: return@Button
                busy = true
                message = null
                scope.launch {
                    val error = withContext(Dispatchers.IO) {
                        IncrementalBackupRunner(context).restore(draft.settings(), password, version, destination.value, { message = it }, { false })
                    }
                    message = error ?: message
                    busy = false
                }
            }) { Text(stringResource(R.string.restore_run)) }
            OutlinedButton(onClick = onClose, enabled = !busy) { Text(stringResource(R.string.button_close)) }
        }
    }
}
