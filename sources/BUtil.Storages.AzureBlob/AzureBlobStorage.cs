using Azure.Core.Pipeline;
using Azure.Storage;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using BUtil.Core.FileSystem;
using BUtil.Core.Misc;
using BUtil.Interop.Logs;
using BUtil.Core.Storages;
using BUtil.Tls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace BUtil.Storages.AzureBlob;

class AzureBlobStorage : StorageBase<AzureBlobStorageSettingsV2>
{
    private readonly BlobContainerClient _container;
    private readonly HttpCertificateTrust _trust;

    internal AzureBlobStorage(ILog log, AzureBlobStorageSettingsV2 settings, bool autodetectConnectionSettings = false)
        : base(log, settings)
    {
        if (string.IsNullOrWhiteSpace(Settings.AccountName))
            throw new InvalidDataException("Account name is not specified.");
        if (!IsValidAccountName(Settings.AccountName))
            throw new InvalidDataException("Account name is invalid.");
        if (string.IsNullOrWhiteSpace(Settings.AccountKey))
            throw new InvalidDataException("Account key is not specified.");
        if (string.IsNullOrWhiteSpace(Settings.ContainerName))
            throw new InvalidDataException("Container name is not specified.");
        if (!IsValidContainerName(Settings.ContainerName))
            throw new InvalidDataException("Container name is invalid.");
        if (!string.IsNullOrWhiteSpace(Settings.PathPrefix))
            RemotePaths.NormalizeRelative(Settings.PathPrefix);

        _trust = new HttpCertificateTrust(
            Settings.TrustedCertificate,
            autodetectConnectionSettings,
            message => Log.WriteLine(LoggingEvent.Error, message));
        var credential = new StorageSharedKeyCredential(Settings.AccountName, Settings.AccountKey);
        var serviceUri = new Uri($"https://{Settings.AccountName}.blob.core.windows.net");
        _container = new BlobServiceClient(serviceUri, credential, new BlobClientOptions
        {
            Transport = new HttpClientTransport(ExtraRootHttp.CreateHandler(_trust)),
        }).GetBlobContainerClient(Settings.ContainerName);
    }

    private string GetKey(string? relativePath)
    {
        var normalized = RemotePaths.NormalizeRelative(relativePath, allowEmpty: true);
        if (string.IsNullOrWhiteSpace(Settings.PathPrefix))
            return normalized;
        var prefix = RemotePaths.NormalizeRelative(Settings.PathPrefix);
        return string.IsNullOrEmpty(normalized) ? prefix : $"{prefix}/{normalized}";
    }

    private string GetRelativePath(string key)
    {
        var prefix = string.IsNullOrWhiteSpace(Settings.PathPrefix)
            ? string.Empty
            : RemotePaths.NormalizeRelative(Settings.PathPrefix) + "/";
        if (!string.IsNullOrEmpty(prefix) && key.StartsWith(prefix, StringComparison.Ordinal))
            key = key[prefix.Length..];
        return key;
    }

    private static bool IsUnderPrefix(string? key, string prefix)
    {
        return !string.IsNullOrEmpty(key) &&
            (string.IsNullOrEmpty(prefix) || key.StartsWith(prefix, StringComparison.Ordinal));
    }

    public override string? Test()
    {
        try
        {
            _ = _container.Exists().Value;
            return null;
        }
        catch (Exception e)
        {
            return ExceptionHelper.ToLogString(e);
        }
        finally
        {
            _trust.ApplyDetected(hex => Settings.TrustedCertificate = hex);
        }
    }

    public override bool Exists(string relativeFileName)
    {
        try
        {
            return _container.GetBlobClient(GetKey(relativeFileName)).Exists().Value;
        }
        catch
        {
            return false;
        }
    }

    public override IStorageUploadResult Upload(string sourceFile, string relativeFileName)
    {
        _container.GetBlobClient(GetKey(relativeFileName)).Upload(sourceFile, overwrite: true);
        return new IStorageUploadResult
        {
            StorageFileName = GetKey(relativeFileName),
            StorageFileNameSize = new FileInfo(sourceFile).Length,
        };
    }

    public override void Download(string relativeFileName, string targetFileName)
    {
        var targetFolder = Path.GetDirectoryName(targetFileName);
        if (!string.IsNullOrWhiteSpace(targetFolder))
            Directory.CreateDirectory(targetFolder);

        var tmp = targetFileName + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            _container.GetBlobClient(GetKey(relativeFileName)).DownloadTo(tmp);
            File.Move(tmp, targetFileName, true);
        }
        catch
        {
            if (File.Exists(tmp)) File.Delete(tmp);
            throw;
        }
    }

    public override void Delete(string relativeFileName)
    {
        _container.GetBlobClient(GetKey(relativeFileName)).DeleteIfExists();
    }

    public override void DeleteFolder(string relativeFolderName)
    {
        var prefix = GetKey(relativeFolderName);
        if (!string.IsNullOrEmpty(prefix)) prefix += "/";
        foreach (var item in _container.GetBlobs(BlobTraits.None, BlobStates.None, prefix, CancellationToken.None))
        {
            if (!IsUnderPrefix(item.Name, prefix))
                continue;
            _container.GetBlobClient(item.Name).DeleteIfExists();
        }
    }

    public override void Move(string fromRelativeFileName, string toRelativeFileName)
    {
        var fromBlob = _container.GetBlobClient(GetKey(fromRelativeFileName));
        var toBlob = _container.GetBlobClient(GetKey(toRelativeFileName));

        var tmp = Path.Combine(Path.GetTempPath(), "butil-azure-move-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                fromBlob.DownloadTo(fs);
                fs.Position = 0;
                toBlob.Upload(fs, overwrite: true);
            }
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
        fromBlob.DeleteIfExists();
    }

    public override DateTime GetModifiedTime(string relativeFileName)
    {
        var props = _container.GetBlobClient(GetKey(relativeFileName)).GetProperties().Value;
        return props.LastModified.UtcDateTime;
    }

    public override string[] GetFiles(string? relativeFolderName = null, SearchOption option = SearchOption.TopDirectoryOnly)
    {
        var prefix = GetKey(relativeFolderName);
        if (!string.IsNullOrEmpty(prefix)) prefix += "/";

        if (option == SearchOption.AllDirectories)
        {
            return [.. _container
                .GetBlobs(BlobTraits.None, BlobStates.None, prefix, CancellationToken.None)
                .Where(b => IsUnderPrefix(b.Name, prefix) && !b.Name.EndsWith('/'))
                .Select(b => GetRelativePath(b.Name))];
        }

        return [.. _container
            .GetBlobsByHierarchy(BlobTraits.None, BlobStates.None, "/", prefix)
            .Where(item => item.IsBlob && IsUnderPrefix(item.Blob.Name, prefix) && !item.Blob.Name.EndsWith('/'))
            .Select(item => GetRelativePath(item.Blob.Name))];
    }

    public override string[] GetFolders(string? relativeFolderName, string? mask = null)
    {
        var prefix = GetKey(relativeFolderName);
        if (!string.IsNullOrEmpty(prefix)) prefix += "/";

        return [.. _container
            .GetBlobsByHierarchy(BlobTraits.None, BlobStates.None, "/", prefix)
            .Where(item => item.IsPrefix && IsUnderPrefix(item.Prefix, prefix))
            .Select(item => GetRelativePath(item.Prefix.TrimEnd('/')))
            .Where(name => mask == null || LinuxFileHelper.FitsMask(Path.GetFileName(name), mask))];
    }

    public override void Dispose()
    {
    }

    private static bool IsValidAccountName(string accountName)
    {
        if (accountName.Length is < 3 or > 24)
            return false;

        foreach (var c in accountName)
        {
            if (c is not (>= 'a' and <= 'z') and not (>= '0' and <= '9'))
                return false;
        }

        return true;
    }

    internal static bool IsValidContainerName(string containerName)
    {
        if (containerName.Length is < 3 or > 63)
            return false;
        if (containerName[0] == '-' || containerName[^1] == '-')
            return false;
        if (containerName.Contains("--", StringComparison.Ordinal))
            return false;

        foreach (var c in containerName)
        {
            if (c is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-')
                return false;
        }

        return true;
    }
}
