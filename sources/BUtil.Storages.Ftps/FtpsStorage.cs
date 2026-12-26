using BUtil.Core;
using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.FileSystem;
using BUtil.Interop.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Storages;
using BUtil.Tls;
using FluentFTP;
using System;
using System.IO;
using System.Linq;
using System.Net.Security;

namespace BUtil.Storages.Ftps;

class FtpsStorage : StorageBase<FtpsStorageSettingsV2>
{
    private readonly string? _normalizedFolder;
    private readonly FtpClient _client;
    private readonly bool _autodetectConnectionSettings;
    private string? _detectedCertificate;

    internal FtpsStorage(ILog log, FtpsStorageSettingsV2 settings, bool autodetectConnectionSettings)
        : base(log, settings)
    {
        if (string.IsNullOrWhiteSpace(Settings.Host))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.Server_Field_Address_Validation);
        if (Settings.Port < 0) // 0 - default.
            throw new InvalidDataException(BUtil.Core.Localization.Resources.Server_Field_Port_Validation);
        if (string.IsNullOrWhiteSpace(Settings.User))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.User_Field_Validation);
        if (string.IsNullOrWhiteSpace(Settings.Password))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.Password_Field_Validation_NotSpecified);

        _normalizedFolder = LinuxFileHelper.NormalizeNullablePath(Settings.Folder);
        _autodetectConnectionSettings = autodetectConnectionSettings;

        _client = Mount();
    }

    private readonly object _uploadLock = new();

    public override IStorageUploadResult Upload(string sourceFile, string relativeFileName)
    {
        lock (_uploadLock) // because we're limited by upload speed by Server and Internet
        {
            var remotePath = GetRemoteNotNullablePath(relativeFileName);
            var status = _client.UploadFile(sourceFile, remotePath, FtpRemoteExists.Overwrite, true);
            if (status != FtpStatus.Success)
                throw new IOException($"Failed to upload FTPS file \"{sourceFile}\" to \"{remotePath}\". Status: {status}");

            return new IStorageUploadResult
            {
                StorageFileName = remotePath,
                StorageFileNameSize = new FileInfo(sourceFile).Length,
            };
        }
    }

    public override void DeleteFolder(string relativeFolderName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFolderName);
        _client.DeleteDirectory(remotePath);
    }

    public override string[] GetFolders(string? relativeFolderName, string? mask = null)
    {
        FtpListOption listOption = FtpListOption.Auto;
        var remotePath = GetRemotePath(relativeFolderName, true);

        return this._client
            .GetListing(remotePath, listOption)
            .Where(x => x.Type == FtpObjectType.Directory)
            .Select(x => x.FullName)
            .Select(LinuxFileHelper.NormalizeNotNullablePath)
            .Select(x => _normalizedFolder == null ? x : x[_normalizedFolder.Length..])
            .Select(LinuxFileHelper.NormalizeNotNullablePath)
            .Where(x => mask == null || LinuxFileHelper.FitsMask(Path.GetFileName(x), mask))
            .ToArray();
    }

    private FtpClient Mount()
    {
        Log.WriteLine(LoggingEvent.Debug, $"Mount");

        if (!string.IsNullOrWhiteSpace(this.Settings.MountPowershellScript))
        {
            if (PlatformSpecificExperience.Instance.SupportManager.CanLaunchScripts &&
                !PlatformSpecificExperience.Instance.SupportManager.LaunchScript(Log, this.Settings.MountPowershellScript, Settings.Password))
                throw new InvalidOperationException($"Cannot mount");
        }

        var client = new FtpClient(Settings.Host, Settings.User, Settings.Password, Settings.Port);
        client.Config.EncryptionMode = GetFtpEncryptionMode();
        // FluentFTP defaults to TLS 1.2. Forcing the OS default negotiates TLS 1.3, and Synology then answers 426 after creating the file.
        client.ValidateCertificate += OnClientValidateCertificate;
        try
        {
            client.Connect();
            return client;
        }
        catch
        {
            client.Dispose();
            ApplyDetectedCertificate();
            throw;
        }
    }

    private void OnClientValidateCertificate(FluentFTP.Client.BaseClient.BaseFtpClient control, FtpSslValidationEventArgs e)
    {
        if (e.PolicyErrors == SslPolicyErrors.None)
        {
            e.Accept = true;
            return;
        }

        if (ServerCertificateTrust.IsTrustedByExtraRoots(e.Certificate, e.Chain, Settings.Host))
        {
            e.Accept = true;
            return;
        }

        var receivedCertificate = e.Certificate?.GetRawCertDataString();
        if (!string.IsNullOrWhiteSpace(receivedCertificate) &&
            FtpsCertificatePin.Matches(Settings.TrustedCertificate, receivedCertificate))
        {
            e.Accept = true;
            return;
        }

        if (_autodetectConnectionSettings && !string.IsNullOrWhiteSpace(receivedCertificate))
        {
            _detectedCertificate = receivedCertificate;
            Log.WriteLine(LoggingEvent.Error, "FTPS server certificate was received and filled in the UI. Verify it out-of-band and click Save if trusted.");
        }

        var message = string.Format(BUtil.Core.Localization.Resources.Ftps_CertificateRejected, e.PolicyErrors);
        Log.WriteLine(LoggingEvent.Error, message);
        throw new InvalidOperationException(message);
    }

    private void ApplyDetectedCertificate()
    {
        if (string.IsNullOrWhiteSpace(_detectedCertificate))
            return;

        Settings.TrustedCertificate = _detectedCertificate;
    }

    private FtpEncryptionMode GetFtpEncryptionMode()
    {
        return Settings.Encryption switch
        {
            FtpsStorageEncryptionV2.Explicit => FtpEncryptionMode.Explicit,
            FtpsStorageEncryptionV2.Implicit => FtpEncryptionMode.Implicit,
            _ => throw new ArgumentOutOfRangeException(nameof(Settings.Encryption)),
        };
    }

    private void Unmount()
    {
        Log.WriteLine(LoggingEvent.Debug, $"Unmount");
        if (_client.IsConnected)
        {
            _client.Disconnect();
        }
        _client.Dispose();

        if (!string.IsNullOrWhiteSpace(this.Settings.UnmountPowershellScript))
        {
            if (PlatformSpecificExperience.Instance.SupportManager.CanLaunchScripts &&
                !PlatformSpecificExperience.Instance.SupportManager.LaunchScript(Log, this.Settings.UnmountPowershellScript, Settings.Password))
                throw new InvalidOperationException($"Cannot unmount");
        }
    }

    public override string? Test()
    {
        if (!string.IsNullOrWhiteSpace(Settings.Folder) && !_client.DirectoryExists(Settings.Folder))
        {
            return BUtil.Core.Localization.Resources.Field_Folder_Validation_NotExist;
        }
        else
        {
            try
            {
                _client.GetListing();
            }
            catch (Exception e)
            {
                return ExceptionHelper.ToLogString(e);
            }
        }
        return null;
    }

    public override bool Exists(string relativeFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        return _client.FileExists(remotePath);
    }

    public override void Delete(string relativeFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        _client.DeleteFile(remotePath);
    }

    public override void Download(string relativeFileName, string targetFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        var status = _client.DownloadFile(targetFileName, remotePath);
        if (status != FtpStatus.Success)
        {
            throw new IOException($"Failed to download FTPS file \"{remotePath}\" to \"{targetFileName}\". Status: {status}");
        }
    }

    private string? GetRemotePath(string? relativePath, bool allowNull)
    {
        var normalizedRelativePath = LinuxFileHelper.NormalizeNullablePath(relativePath);
        if (!allowNull && string.IsNullOrWhiteSpace(normalizedRelativePath))
        {
            throw new ArgumentNullException(nameof(relativePath));
        }
        return normalizedRelativePath == null ? _normalizedFolder : string.IsNullOrWhiteSpace(_normalizedFolder) ? normalizedRelativePath : FileHelper.Combine('/', _normalizedFolder, normalizedRelativePath);
    }

    private string GetRemoteNotNullablePath(string relativePath)
    {
        var normalizedRelativePath = LinuxFileHelper.NormalizeNullablePath(relativePath);
        if (string.IsNullOrWhiteSpace(normalizedRelativePath))
            throw new ArgumentNullException(nameof(relativePath));
        return string.IsNullOrWhiteSpace(this._normalizedFolder)
            ? normalizedRelativePath
            : FileHelper.Combine('/', this._normalizedFolder, normalizedRelativePath);
    }

    public override string[] GetFiles(string? relativeFolderName = null, SearchOption option = SearchOption.TopDirectoryOnly)
    {
        FtpListOption listOption = FtpListOption.Auto;
        if (option == SearchOption.AllDirectories)
            listOption |= FtpListOption.Recursive;

        var remoteFolder = GetRemotePath(relativeFolderName, true);
        return this._client
            .GetListing(remoteFolder, listOption)
            .Where(x => x.Type == FtpObjectType.File)
            .Select(x => x.FullName)
            .Select(LinuxFileHelper.NormalizeNotNullablePath)
            .Select(x => _normalizedFolder == null ? x : x[_normalizedFolder.Length..])
            .Select(LinuxFileHelper.NormalizeNotNullablePath)
            .ToArray();
    }

    public override DateTime GetModifiedTime(string relativeFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        return _client.GetModifiedTime(remotePath);
    }

    public override void Dispose()
    {
        Unmount();
    }

    public override void Move(string fromRelativeFileName, string toRelativeFileName)
    {
        var fromRemotePath = GetRemoteNotNullablePath(fromRelativeFileName);
        var toRemotePath = GetRemoteNotNullablePath(toRelativeFileName);

        var dir = Path.GetDirectoryName(toRemotePath);
        if (!string.IsNullOrWhiteSpace(dir) && !_client.DirectoryExists(dir))
            _client.CreateDirectory(dir);

        if (!_client.MoveFile(fromRemotePath, toRemotePath))
            throw new IOException($"Failed to move FTPS file from \"{fromRemotePath}\" to \"{toRemotePath}\".");
    }
}
