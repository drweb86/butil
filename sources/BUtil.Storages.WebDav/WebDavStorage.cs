using BUtil.Core.FileSystem;
using BUtil.Core.Misc;
using BUtil.Interop.Logs;
using BUtil.Core.Storages;
using BUtil.Tls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security;
using System.Text;
using WebDav;

namespace BUtil.Storages.WebDav;

class WebDavStorage : StorageBase<WebDavStorageSettingsV2>
{
    private readonly WebDavClient _client;
    private readonly string _basePath;
    private readonly HttpCertificateTrust _trust;

    internal WebDavStorage(ILog log, WebDavStorageSettingsV2 settings, bool autodetectConnectionSettings = false)
        : base(log, settings)
    {
        if (string.IsNullOrWhiteSpace(Settings.Host))
            throw new InvalidDataException("Host is not specified.");

        var isOAuth = Settings.Preset == "YandexDisk";
        if (!isOAuth && string.IsNullOrWhiteSpace(Settings.User))
            throw new InvalidDataException("User is not specified.");

        if (!Settings.UseHttps)
            throw new InvalidDataException("WebDAV requires HTTPS.");

        var portPart = string.Empty;
        if (Settings.Port > 0 && Settings.Port != 443)
            portPart = $":{Settings.Port}";

        _basePath = "/" + Settings.BasePath.Trim('/');

        _trust = new HttpCertificateTrust(
            Settings.TrustedCertificate,
            autodetectConnectionSettings,
            message => Log.WriteLine(LoggingEvent.Error, message));
        var httpClient = new HttpClient(ExtraRootHttp.CreateHandler(_trust))
        {
            BaseAddress = new Uri($"https://{Settings.Host}{portPart}"),
        };
        if (isOAuth)
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("OAuth", Settings.Password);
        else
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Settings.User}:{Settings.Password}"));
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        }

        _client = new WebDavClient(httpClient);
    }

    internal string GetUri(string? relativePath)
    {
        var prefix = _basePath.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(relativePath))
            return prefix + "/";

        var normalized = NormalizeRelativePath(relativePath);
        var encoded = string.Join("/", normalized.Split('/').Select(Uri.EscapeDataString));
        return string.IsNullOrEmpty(prefix) ? "/" + encoded : $"{prefix}/{encoded}";
    }

    internal bool TryToRelativePath(string? resourceUri, out string relativePath)
    {
        relativePath = string.Empty;
        if (string.IsNullOrEmpty(resourceUri))
            return false;

        if (!TryGetUnescapedPath(resourceUri, out var path))
            return false;

        path = path.Replace('\\', '/');
        var prefix = _basePath.TrimEnd('/');
        string remainder;
        if (string.IsNullOrEmpty(prefix))
        {
            remainder = path.Trim('/');
        }
        else if (IsAbsolutePath(path))
        {
            if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                path.Equals(prefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                remainder = string.Empty;
            }
            else if (path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                remainder = path[(prefix.Length + 1)..];
            }
            else
            {
                return false;
            }
        }
        else
        {
            remainder = path;
        }

        remainder = remainder.Trim('/');
        if (string.IsNullOrEmpty(remainder))
        {
            relativePath = string.Empty;
            return true;
        }

        return TryNormalizeRelativePath(remainder, allowEmpty: false, out relativePath);
    }

    private static string NormalizeRelativePath(string relativePath)
    {
        if (!TryNormalizeRelativePath(relativePath, allowEmpty: false, out var normalized))
            throw new SecurityException("WebDAV path is outside the configured base path.");
        return normalized;
    }

    internal static bool TryNormalizeRelativePath(string relativePath, bool allowEmpty, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(relativePath))
            return allowEmpty;

        if (ContainsControlChars(relativePath))
            return false;

        var candidate = relativePath.Replace('\\', '/').Trim('/');
        if (string.IsNullOrEmpty(candidate))
            return allowEmpty;

        if (candidate.Length >= 2 && candidate[1] == ':')
            return false;

        var parts = candidate.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return allowEmpty;

        foreach (var part in parts)
        {
            if (part == "." || part == "..")
                return false;
        }

        normalized = string.Join("/", parts);
        return true;
    }

    private static bool TryGetUnescapedPath(string resourceUri, out string path)
    {
        path = string.Empty;
        string raw;
        if (Uri.TryCreate(resourceUri, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            raw = GetOriginalPath(uri);
        }
        else
        {
            raw = resourceUri;
            var cut = raw.IndexOfAny(['?', '#']);
            if (cut >= 0)
                raw = raw[..cut];
        }

        try
        {
            path = Uri.UnescapeDataString(raw);
            return !ContainsControlChars(path);
        }
        catch (UriFormatException)
        {
            return false;
        }
    }

    private static string GetOriginalPath(Uri uri)
    {
        var original = uri.OriginalString;
        var schemeIdx = original.IndexOf("://", StringComparison.Ordinal);
        if (schemeIdx < 0)
            return "/";

        var pathStart = original.IndexOf('/', schemeIdx + 3);
        if (pathStart < 0)
            return "/";

        var rawPath = original[pathStart..];
        var cut = rawPath.IndexOfAny(['?', '#']);
        if (cut >= 0)
            rawPath = rawPath[..cut];
        return string.IsNullOrEmpty(rawPath) ? "/" : rawPath;
    }

    private static bool IsAbsolutePath(string path)
    {
        return path.StartsWith('/');
    }

    private static bool ContainsControlChars(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsControl(ch))
                return true;
        }

        return false;
    }

    public override string? Test()
    {
        try
        {
            var result = _client.Propfind(GetUri(null), new PropfindParameters
            {
                ApplyTo = global::WebDav.ApplyTo.Propfind.ResourceOnly,
            }).GetAwaiter().GetResult();
            return result.IsSuccessful ? null : $"WebDAV test failed (HTTP {result.StatusCode})";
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
            var result = _client.Propfind(GetUri(relativeFileName), new PropfindParameters
            {
                ApplyTo = global::WebDav.ApplyTo.Propfind.ResourceOnly,
            }).GetAwaiter().GetResult();
            return result.IsSuccessful && result.Resources.Count > 0;
        }
        catch
        {
            return false;
        }
    }

    public override IStorageUploadResult Upload(string sourceFile, string relativeFileName)
    {
        var dirPart = relativeFileName.Replace('\\', '/').Contains('/')
            ? string.Join("/", relativeFileName.Replace('\\', '/').Split('/').SkipLast(1))
            : null;
        if (!string.IsNullOrEmpty(dirPart))
            EnsureDirectoryExists(dirPart);

        if (Exists(relativeFileName))
            Delete(relativeFileName);

        using var fs = File.OpenRead(sourceFile);
        var result = _client.PutFile(GetUri(relativeFileName), fs).GetAwaiter().GetResult();
        if (!result.IsSuccessful)
            throw new InvalidOperationException($"Upload failed (HTTP {result.StatusCode}): {relativeFileName}");

        return new IStorageUploadResult
        {
            StorageFileName = relativeFileName,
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
            var result = _client.GetRawFile(GetUri(relativeFileName)).GetAwaiter().GetResult();
            if (!result.IsSuccessful)
                throw new InvalidOperationException($"Download failed (HTTP {result.StatusCode}): {relativeFileName}");

            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                result.Stream.CopyTo(fs);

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
        _client.Delete(GetUri(relativeFileName)).GetAwaiter().GetResult();
    }

    public override void DeleteFolder(string relativeFolderName)
    {
        _client.Delete(GetUri(relativeFolderName)).GetAwaiter().GetResult();
    }

    public override void Move(string fromRelativeFileName, string toRelativeFileName)
    {
        var dirPart = toRelativeFileName.Replace('\\', '/').Contains('/')
            ? string.Join("/", toRelativeFileName.Replace('\\', '/').Split('/').SkipLast(1))
            : null;
        if (!string.IsNullOrEmpty(dirPart))
            EnsureDirectoryExists(dirPart);

        _client.Move(GetUri(fromRelativeFileName), GetUri(toRelativeFileName),
            new MoveParameters { Overwrite = true }).GetAwaiter().GetResult();
    }

    public override DateTime GetModifiedTime(string relativeFileName)
    {
        var result = _client.Propfind(GetUri(relativeFileName), new PropfindParameters
        {
            ApplyTo = global::WebDav.ApplyTo.Propfind.ResourceOnly,
        }).GetAwaiter().GetResult();

        if (!result.IsSuccessful || result.Resources.Count == 0)
            throw new InvalidOperationException($"Cannot get metadata for: {relativeFileName}");

        return result.Resources.First().LastModifiedDate?.ToUniversalTime() ?? DateTime.UtcNow;
    }

    public override string[] GetFiles(string? relativeFolderName = null, SearchOption option = SearchOption.TopDirectoryOnly)
    {
        var files = new List<string>();
        CollectFiles(relativeFolderName, files, option);
        return [.. files];
    }

    private void CollectFiles(string? relativeFolderName, List<string> files, SearchOption option)
    {
        var result = _client.Propfind(GetUri(relativeFolderName), new PropfindParameters
        {
            ApplyTo = global::WebDav.ApplyTo.Propfind.ResourceAndChildren,
        }).GetAwaiter().GetResult();

        if (!result.IsSuccessful)
            return;

        foreach (var resource in result.Resources.Skip(1)) // skip self
        {
            if (!TryToRelativePath(resource.Uri, out var rel) || string.IsNullOrEmpty(rel))
                continue;
            if (resource.IsCollection)
            {
                if (option == SearchOption.AllDirectories)
                    CollectFiles(rel, files, option);
            }
            else
            {
                files.Add(rel);
            }
        }
    }

    public override string[] GetFolders(string? relativeFolderName, string? mask = null)
    {
        var result = _client.Propfind(GetUri(relativeFolderName), new PropfindParameters
        {
            ApplyTo = global::WebDav.ApplyTo.Propfind.ResourceAndChildren,
        }).GetAwaiter().GetResult();

        if (!result.IsSuccessful)
            return [];

        return [.. result.Resources
            .Skip(1)
            .Where(r => r.IsCollection)
            .Select(r => TryToRelativePath(r.Uri, out var rel) ? rel : null)
            .Where(p => !string.IsNullOrEmpty(p))
            .Select(p => p!)
            .Where(p => mask == null || LinuxFileHelper.FitsMask(Path.GetFileName(p), mask))];
    }

    private void EnsureDirectoryExists(string relativePath)
    {
        var parts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = string.Empty;
        foreach (var part in parts)
        {
            current = string.IsNullOrEmpty(current) ? part : $"{current}/{part}";
            if (!Exists(current))
                _client.Mkcol(GetUri(current)).GetAwaiter().GetResult();
        }
    }

    public override void Dispose()
    {
        _client.Dispose();
    }
}
