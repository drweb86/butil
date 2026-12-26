using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Interop.Tasks;
using BUtil.Tasks.IncrementalBackup;
using BUtil.Core;
using BUtil.Core.FileSystem;
using BUtil.Core.Localization;
using BUtil.Core.Logs;
using BUtil.Interop.Logs;
using BUtil.Core.Options;
using BUtil.Core.Services;
using BUtil.UI;
using BUtil.UI.Tasks.Controls;
using System;
using System.Collections.Generic;

namespace BUtil.Tasks.IncrementalBackup.UI.Controls;

public class EditIncrementalBackupTaskViewModel : BUtil.UI.Controls.ViewModelBase
{
    private readonly string _taskName;
    private readonly string _originalPassword;
    private bool _passwordChangeConfirmed;

    public EditIncrementalBackupTaskViewModel(string taskName, bool isNew)
    {
        _taskName = taskName;
        IsNew = isNew;

        var storeService = new TaskStore(new LocalFileSystem());
        var task = isNew
            ? new TaskV2 { Name = taskName, Model = new IncrementalBackupModelOptionsV2() }
            : storeService.Load(taskName) ?? new TaskV2 { Name = taskName, Model = new IncrementalBackupModelOptionsV2() };
        TaskIdentityViewModel = new TaskIdentityViewModel(isNew, task.Model, task.Name);
        TaskIdentityViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TaskIdentityViewModel.Name))
                FormErrorsText = null;
        };
        SetWindowTitleForEdit(taskName, isNew);
        var model = (IncrementalBackupModelOptionsV2)task.Model;
        _originalPassword = model.Password;
        EncryptionTaskViewModel = new BUtil.UI.Controls.EncryptionTaskViewModel(model.Password, true, false, isNew, canCopyPassword: true);
        EncryptionTaskViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BUtil.UI.Controls.EncryptionTaskViewModel.Password))
                FormErrorsText = null;
        };

        var schedule = PlatformSpecificExperience.Instance.GetTaskSchedulerService();
        WhenTaskViewModel = new BUtil.UI.Controls.WhenTaskViewModel(isNew ? new ScheduleInfo() : schedule.GetSchedule(taskName) ?? new ScheduleInfo(), isNew);
        StorageViewModel = new BUtil.UI.Controls.StorageViewModel(model.To, Resources.LeftMenu_Where, isNew, Resources.IncrementalBackup_Storage_Help);
        StorageViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(BUtil.UI.Controls.StorageViewModel.SelectedProvider)
                or nameof(BUtil.UI.Controls.StorageViewModel.Quota)
                or nameof(BUtil.UI.Controls.StorageViewModel.Error))
                FormErrorsText = null;
        };
        WhatTaskViewModel = new WhatTaskViewModel(model.Items, model.FileExcludePatterns, isNew);
        WhatTaskViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WhatTaskViewModel.SourceItemsError))
                FormErrorsText = null;
        };
    }

    public bool IsNew { get; set; }
    public TaskIdentityViewModel TaskIdentityViewModel { get; }
    public BUtil.UI.Controls.EncryptionTaskViewModel EncryptionTaskViewModel { get; }
    public BUtil.UI.Controls.WhenTaskViewModel WhenTaskViewModel { get; }
    public BUtil.UI.Controls.StorageViewModel StorageViewModel { get; }
    public WhatTaskViewModel WhatTaskViewModel { get; }

    #region FormErrorsText

    private string? _formErrorsText;

    public string? FormErrorsText
    {
        get => _formErrorsText;
        set
        {
            if (value == _formErrorsText)
                return;
            _formErrorsText = value;
            OnPropertyChanged(nameof(FormErrorsText));
        }
    }

    #endregion

    #region Commands

#pragma warning disable CA1822
    public void ButtonCancelCommand()
#pragma warning restore CA1822
    {
        TaskUINavigation.ReturnToTasksList();
    }

    public void ButtonOkCommand()
    {
        FormErrorsText = null;
        var errors = new List<string>();
        if (!TaskIdentityViewModel.Validate(IsNew ? null : _taskName))
            errors.Add($"{Resources.Name_Title}: {TaskIdentityViewModel.NameError}");
        if (!EncryptionTaskViewModel.Validate())
            errors.Add($"{Resources.LeftMenu_Encryption}: {EncryptionTaskViewModel.PasswordError}");
        if (!WhatTaskViewModel.Validate())
            errors.Add($"{Resources.LeftMenu_What}: {WhatTaskViewModel.SourceItemsError}");
        if (!StorageViewModel.Validate())
            errors.Add($"{StorageViewModel.Title}: {StorageViewModel.Error}");
        if (errors.Count > 0)
        {
            FormErrorsText = string.Join(Environment.NewLine, errors);
            return;
        }

        var newTask = new TaskV2
        {
            Name = TaskIdentityViewModel.Name.TrimEnd(),
            Model = new IncrementalBackupModelOptionsV2
            {
                Password = EncryptionTaskViewModel.Password,
                To = StorageViewModel.GetStorageSettings(),
                FileExcludePatterns = WhatTaskViewModel.GetListFileExcludePatterns(),
                Items = WhatTaskViewModel.GetListSourceItemV2s(),
            }
        };

        if (!TaskV2Validator.TryValidate(newTask, true, IsNew ? null : _taskName, out var error))
        {
            var detectedInfo = StorageViewModel.ApplyDetectedConnectionTrustAndBuildInfo(((IncrementalBackupModelOptionsV2)newTask.Model).To);
            if (!string.IsNullOrWhiteSpace(detectedInfo))
            {
                FormErrorsText = detectedInfo;
                return;
            }
            StorageViewModel.ApplyExternalError(error);
            FormErrorsText = $"{StorageViewModel.Title}: {error}";
            return;
        }

        if (!IsNew &&
            !string.Equals(_originalPassword, EncryptionTaskViewModel.Password, StringComparison.Ordinal) &&
            !_passwordChangeConfirmed &&
            BUtil.Tasks.Common.Storage.StoragePasswordRotation.StateExists(StorageViewModel.GetStorageSettings()) &&
            !BUtil.Tasks.Common.Storage.StoragePasswordRotation.StorageAlreadyUsesPassword(
                StorageViewModel.GetStorageSettings(),
                EncryptionTaskViewModel.Password))
        {
            ConfirmMessage = Resources.Password_Change_Confirm;
            return;
        }

        if (!IsNew && !string.Equals(_originalPassword, EncryptionTaskViewModel.Password, StringComparison.Ordinal))
        {
            var rotationError = BUtil.Tasks.Common.Storage.StoragePasswordRotation.TryChange(
                StorageViewModel.GetStorageSettings(),
                _originalPassword,
                EncryptionTaskViewModel.Password);
            _passwordChangeConfirmed = false;
            if (!string.IsNullOrWhiteSpace(rotationError))
            {
                FormErrorsText = Resources.Password_Change_Failed + Environment.NewLine + rotationError;
                return;
            }
        }

        var storeService = new TaskStore(new LocalFileSystem());
        var scheduler = PlatformSpecificExperience.Instance.GetTaskSchedulerService();
        if (!IsNew)
        {
            storeService.Delete(_taskName);
            scheduler.Unschedule(_taskName);
            LogService.MoveLogs(_taskName, newTask.Name);
        }
        storeService.Save(newTask);
        scheduler.Schedule(newTask.Name, WhenTaskViewModel.GetScheduleInfo());

        TaskUINavigation.ReturnToTasksList();
    }

    #endregion

    #region Labels
    public static string Button_Cancel => Resources.Button_Cancel;
    public static string Button_OK => Resources.Button_OK;

    #endregion

    #region ConfirmMessage

    private string? _confirmMessage;

    public string? ConfirmMessage
    {
        get => _confirmMessage;
        set
        {
            if (value == _confirmMessage)
                return;
            _confirmMessage = value;
            OnPropertyChanged(nameof(ConfirmMessage));
        }
    }

    public void ConfirmPasswordChangeCommand()
    {
        ConfirmMessage = null;
        _passwordChangeConfirmed = true;
        ButtonOkCommand();
    }

    public void CancelConfirmCommand()
    {
        ConfirmMessage = null;
        _passwordChangeConfirmed = false;
    }

    #endregion
}
