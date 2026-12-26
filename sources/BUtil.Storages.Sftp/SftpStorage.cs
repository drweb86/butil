using BUtil.Core;
using BUtil.Core.FileSystem;
using BUtil.Interop.Logs;
using BUtil.Core.Misc;
using BUtil.Core.Storages;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Threading;

namespace BUtil.Storages.Sftp;

class SftpStorage : StorageBase<SftpStorageSettingsV2>
{
    public static readonly int DefaultPort = 22;
    private static readonly PropertyInfo SftpSessionProperty =
        typeof(SftpClient).GetProperty("SftpSession", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("SSH.NET SFTP session is unavailable.");

    private readonly SftpClient _client;

    internal SftpStorage(ILog log, SftpStorageSettingsV2 settings, bool testingConnection)
        : base(log, settings)
    {
        if (string.IsNullOrWhiteSpace(Settings.Host))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.Server_Field_Address_Validation);
        if (Settings.Port < 0) // 0 - default.
            throw new InvalidDataException(BUtil.Core.Localization.Resources.Server_Field_Port_Validation);
        if (string.IsNullOrWhiteSpace(Settings.User))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.User_Field_Validation);
        if (string.IsNullOrWhiteSpace(Settings.Password) &&
            string.IsNullOrWhiteSpace(Settings.KeyFile))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.SFTP_Validation_PasswordAndKeyNotSpecified);
        if (!testingConnection && string.IsNullOrWhiteSpace(Settings.FingerPrintSHA256))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.FingerPrintSHA256_Field_Validation_Empty);
        if (string.IsNullOrWhiteSpace(Settings.Folder))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.Field_Folder_Validation_Empty);
        if (Settings.Folder == "/")
            throw new InvalidDataException(BUtil.Core.Localization.Resources.SFTPFolder_Field_Validation_RootFolder);
        if (!Settings.Folder.StartsWith("/"))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.SFTPFolder_Field_Validation_InvalidPrefix);
        if (Settings.Folder.EndsWith("/"))
            throw new InvalidDataException(BUtil.Core.Localization.Resources.SFTPFolder_Field_Validation_InvalidPostfix);

        _testingConnection = testingConnection;

        _client = Mount();
    }

    private readonly Lock _uploadLock = new();
    private readonly bool _testingConnection;

    public override IStorageUploadResult Upload(string sourceFile, string relativeFileName)
    {
        lock (_uploadLock) // because we're limited by upload speed by Server and Internet
        {
            var remotePath = GetRemoteNotNullablePath(relativeFileName);
            EnsureParentPathDoesNotFollowSymlinks(remotePath);
            if (TryLStat(remotePath, out var existing))
            {
                if (existing.IsSymbolicLink)
                    throw new SecurityException($"SFTP path \"{remotePath}\" is a symbolic link.");
                RemoveFile(remotePath);
            }

            var destinationDirectory = Path.GetDirectoryName(relativeFileName) ?? string.Empty;
            if (destinationDirectory != string.Empty)
                CreateDirectory(destinationDirectory);

            using (FileStream fs = File.OpenRead(sourceFile))
            {
                _client.UploadFile(fs, remotePath);
            }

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
        EnsurePathDoesNotFollowSymlinks(remotePath);
        DeleteDirectoryRecursive(remotePath);
    }


    private SftpClient Mount()
    {
        Log.WriteLine(LoggingEvent.Debug, $"Mount");

        if (!string.IsNullOrWhiteSpace(this.Settings.MountPowershellScript))
        {
            if (PlatformSpecificExperience.Instance.SupportManager.CanLaunchScripts &&
                !PlatformSpecificExperience.Instance.SupportManager.LaunchScript(Log, this.Settings.MountPowershellScript, Settings.Password ?? string.Empty))
                throw new InvalidOperationException($"Cannot mount");
        }

        var authenticationMethods = new List<AuthenticationMethod>();
        if (!string.IsNullOrWhiteSpace(Settings.Password))
            authenticationMethods.Add(new PasswordAuthenticationMethod(Settings.User, Settings.Password));
        if (!string.IsNullOrWhiteSpace(Settings.KeyFile))
            authenticationMethods.Add(new PrivateKeyAuthenticationMethod(Settings.KeyFile));

        var connectionInfo = new ConnectionInfo(
            Settings.Host,
            Settings.Port == 0 ? DefaultPort : Settings.Port,
            Settings.User,
            [.. authenticationMethods]);

        var client = new SftpClient(connectionInfo);
        client.HostKeyReceived += Client_HostKeyReceived;
        client.Connect();
        return client;
    }

    private void Client_HostKeyReceived(object? sender, Renci.SshNet.Common.HostKeyEventArgs e)
    {
        var isTrusted = e.FingerPrintSHA256.Cmp(Settings.FingerPrintSHA256);
        e.CanTrust = isTrusted;

        if (_testingConnection && string.IsNullOrWhiteSpace(Settings.FingerPrintSHA256))
        {
            Settings.FingerPrintSHA256 = e.FingerPrintSHA256;
            Log.WriteLine(LoggingEvent.Error, $"SFTP server fingerprint (SHA-256): {e.FingerPrintSHA256}");
            Log.WriteLine(LoggingEvent.Error, "Fingerprint has been filled in the UI. Verify it out-of-band and click Save if trusted.");
        }

        if (!e.CanTrust)
        {
            Log.WriteLine(LoggingEvent.Error, $"Fingerprint from SFTP server is {e.FingerPrintSHA256}. Expected fingerprint is {Settings.FingerPrintSHA256}. Connection will not be accepted (wrong fingerprint or MITM attack?)");
            Log.WriteLine(LoggingEvent.Error, $"If you trust this fingerprint, update connection settings.");
        }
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
                !PlatformSpecificExperience.Instance.SupportManager.LaunchScript(Log, this.Settings.UnmountPowershellScript, Settings.Password ?? string.Empty))
                throw new InvalidOperationException($"Cannot unmount");
        }
    }

    public override string? Test()
    {
        if (!string.IsNullOrWhiteSpace(Settings.Folder) && !_client.Exists(Settings.Folder))
        {
            return BUtil.Core.Localization.Resources.Field_Folder_Validation_NotExist;
        }
        else
        {
            try
            {
                _client.ListDirectory(Settings.Folder!);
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
        EnsureParentPathDoesNotFollowSymlinks(remotePath);
        return TryLStat(remotePath, out _);
    }

    private void CreateDirectory(string relativeFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        EnsureDirectoryExistsRecursive(remotePath);
    }

    public override void Delete(string relativeFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        EnsureParentPathDoesNotFollowSymlinks(remotePath);
        RemoveFile(remotePath);
    }

    public override void Download(string relativeFileName, string targetFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        EnsurePathDoesNotFollowSymlinks(remotePath);
        var targetFolder = Path.GetDirectoryName(targetFileName);
        if (!string.IsNullOrWhiteSpace(targetFolder))
            Directory.CreateDirectory(targetFolder);

        var temporaryFilePath = targetFileName + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            using var outputStream = new FileStream(temporaryFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
            _client.DownloadFile(remotePath, outputStream);
            outputStream.Flush(true);
            outputStream.Close();
            File.Move(temporaryFilePath, targetFileName, true);
        }
        catch
        {
            if (File.Exists(temporaryFilePath))
                File.Delete(temporaryFilePath);
            throw;
        }
    }

    private string? GetRemotePath(string? relativePath, bool allowNull)
    {
        var normalizedRelativePath = LinuxFileHelper.NormalizeNullablePath(relativePath);
        if (!allowNull && string.IsNullOrWhiteSpace(normalizedRelativePath))
            throw new ArgumentNullException(nameof(relativePath));
        return normalizedRelativePath == null ? Settings.Folder : string.IsNullOrWhiteSpace(Settings.Folder) ? normalizedRelativePath : FileHelper.Combine('/', Settings.Folder, normalizedRelativePath);
    }

    private string GetRemoteNotNullablePath(string relativePath)
    {
        var normalizedRelativePath = LinuxFileHelper.NormalizeNullablePath(relativePath);
        if (string.IsNullOrWhiteSpace(normalizedRelativePath))
            throw new ArgumentNullException(nameof(relativePath));
        return FileHelper.Combine('/', Settings.Folder, normalizedRelativePath);
    }

    private void GetFilesInternal(string directory, List<string> files, System.IO.SearchOption option)
    {
        foreach (SftpFile sftpFile in _client.ListDirectory(directory))
        {
            if (sftpFile.Name == "..")
                continue;
            if (sftpFile.Name == ".")
                continue;
            if (sftpFile.IsSymbolicLink)
                continue;

            if (sftpFile.IsDirectory)
            {
                if (option == SearchOption.AllDirectories)
                    GetFilesInternal(sftpFile.FullName, files, option);
            }
            else
            {
                files.Add(sftpFile.FullName);
            }
        }
    }

    public override string[] GetFiles(string? relativeFolderName = null, SearchOption option = SearchOption.TopDirectoryOnly)
    {
        var files = new List<string>();
        var remoteFolder = GetRemotePath(relativeFolderName, true)!;
        EnsurePathDoesNotFollowSymlinks(remoteFolder);
        GetFilesInternal(remoteFolder, files, option);
        return [.. files
            .Select(x => x[Settings.Folder.Length..])
            .Select(LinuxFileHelper.NormalizeNotNullablePath)];
    }

    public override string[] GetFolders(string? relativeFolderName, string? mask = null)
    {
        var directories = new List<string>();
        var remoteFolder = GetRemotePath(relativeFolderName, true)!;
        EnsurePathDoesNotFollowSymlinks(remoteFolder);

        foreach (SftpFile sftpFile in _client.ListDirectory(remoteFolder))
        {
            if (sftpFile.IsSymbolicLink || !sftpFile.IsDirectory)
                continue;
            if (sftpFile.Name == "..")
                continue;
            if (sftpFile.Name == ".")
                continue;

            directories.Add(sftpFile.FullName);
        }
        return [.. directories
            .Select(x => x[Settings.Folder.Length..])
            .Select(LinuxFileHelper.NormalizeNotNullablePath)
            .Where(x => mask == null || LinuxFileHelper.FitsMask(Path.GetFileName(x), mask))];
    }

    public override DateTime GetModifiedTime(string relativeFileName)
    {
        var remotePath = GetRemoteNotNullablePath(relativeFileName);
        EnsurePathDoesNotFollowSymlinks(remotePath);
        return _client.GetLastWriteTimeUtc(remotePath);
    }

    private void EnsureDirectoryExistsRecursive(string remotePath)
    {
        EnsureParentPathDoesNotFollowSymlinks(remotePath);
        if (TryLStat(remotePath, out var existing))
        {
            if (existing.IsSymbolicLink)
                throw new SecurityException($"SFTP path \"{remotePath}\" is a symbolic link.");
            return;
        }

        var parts = remotePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .ToArray();
        var current = remotePath.StartsWith('/') ? "/" : string.Empty;

        foreach (var part in parts)
        {
            current = current == "/" ? "/" + part : string.IsNullOrWhiteSpace(current) ? part : current + "/" + part;
            if (TryLStat(current, out var attributes))
            {
                if (attributes.IsSymbolicLink)
                    throw new SecurityException($"SFTP path \"{current}\" is a symbolic link.");
                continue;
            }

            _client.CreateDirectory(current);
        }
    }

    private void DeleteDirectoryRecursive(string remotePath)
    {
        foreach (var entry in _client.ListDirectory(remotePath))
        {
            if (entry.Name == "." || entry.Name == "..")
                continue;

            if (entry.IsSymbolicLink)
            {
                RemoveFile(entry.FullName);
            }
            else if (entry.IsDirectory)
            {
                DeleteDirectoryRecursive(entry.FullName);
            }
            else
            {
                RemoveFile(entry.FullName);
            }
        }

        RemoveDirectory(remotePath);
    }

    private void EnsurePathDoesNotFollowSymlinks(string remotePath)
    {
        WalkPathComponents(remotePath, includeLast: true);
    }

    private void EnsureParentPathDoesNotFollowSymlinks(string remotePath)
    {
        WalkPathComponents(remotePath, includeLast: false);
    }

    private void WalkPathComponents(string remotePath, bool includeLast)
    {
        var root = Settings.Folder!;
        if (remotePath == root)
            return;

        var prefix = root + "/";
        if (!remotePath.StartsWith(prefix, StringComparison.Ordinal))
            throw new SecurityException("Remote path escapes the configured SFTP folder.");

        var parts = remotePath[prefix.Length..]
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        var lastIndex = includeLast ? parts.Length : parts.Length - 1;
        var current = root;
        for (var i = 0; i < lastIndex; i++)
        {
            current += "/" + parts[i];
            if (!TryLStat(current, out var attributes))
                return;
            if (attributes.IsSymbolicLink)
                throw new SecurityException($"SFTP path \"{current}\" is a symbolic link.");
        }
    }

    private bool TryLStat(string remotePath, out SftpFileAttributes attributes)
    {
        try
        {
            attributes = InvokeSession<SftpFileAttributes>("RequestLStat", remotePath);
            return true;
        }
        catch (SftpPathNotFoundException)
        {
            attributes = null!;
            return false;
        }
    }

    private void RemoveFile(string remotePath)
    {
        InvokeSession("RequestRemove", remotePath);
    }

    private void RemoveDirectory(string remotePath)
    {
        InvokeSession("RequestRmDir", remotePath);
    }

    private T InvokeSession<T>(string methodName, string remotePath)
    {
        var result = InvokeSession(methodName, remotePath);
        return (T)result!;
    }

    private object? InvokeSession(string methodName, string remotePath)
    {
        var session = SftpSessionProperty.GetValue(_client)
            ?? throw new InvalidOperationException("SFTP session is not available.");
        var method = session.GetType().GetMethod(methodName, [typeof(string)])
            ?? throw new InvalidOperationException($"SFTP session method {methodName} is unavailable.");
        try
        {
            return method.Invoke(session, [remotePath]);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    public override void Dispose()
    {
        Unmount();
    }

    public override void Move(string fromRelativeFileName, string toRelativeFileName)
    {
        var fromRemotePath = GetRemoteNotNullablePath(fromRelativeFileName);
        var toRemotePath = GetRemoteNotNullablePath(toRelativeFileName);
        EnsurePathDoesNotFollowSymlinks(fromRemotePath);
        EnsureParentPathDoesNotFollowSymlinks(toRemotePath);
        if (TryLStat(toRemotePath, out var destination) && destination.IsSymbolicLink)
            throw new SecurityException($"SFTP path \"{toRemotePath}\" is a symbolic link.");

        var dir = Path.GetDirectoryName(toRemotePath);
        if (!string.IsNullOrWhiteSpace(dir) && !TryLStat(dir, out _))
            _client.CreateDirectory(dir);

        _client.RenameFile(fromRemotePath, toRemotePath);
    }
}
